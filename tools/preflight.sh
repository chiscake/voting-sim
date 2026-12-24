#!/usr/bin/env bash
# Preflight: fast repository checks that run without Unity.
#
# Usage:
#   tools/preflight.sh            # check what is staged (used by .githooks/pre-commit)
#   tools/preflight.sh --all      # check every tracked file (for CI or a manual run)
#
# Checks:
#   1. Every asset under Assets/ has its .meta, and every .meta has its asset.
#   2. Every scene listed in ProjectSettings/EditorBuildSettings.asset is in the repo.
#   3. ProjectSettings/ProjectVersion.txt matches EXPECTED_UNITY_VERSION.
#   4. No Unity cache or build folders are committed (Library/, Temp/, Logs/, ...).
#   5. Text files are valid UTF-8.
#   6. No leftover merge conflict markers.
#   7. Files larger than MAX_FILE_MB go through Git LFS.
#   8. Player locomotion builders / UAL1 FBX changes ship with the generated
#      PlayerLocomotion.controller, and that controller still has the required
#      states and parameters.
#
# Checks 5-7 look only at added/modified files in staged mode, so old
# files do not block unrelated commits; --all checks everything.
# Check 8 always validates the controller graph; the "controller staged
# together with sources" rule applies in staged mode.

set -u

EXPECTED_UNITY_VERSION="6000.6.6f1"
MAX_FILE_MB=50

MODE="staged"
if [ "$#" -eq 1 ] && [ "$1" = "--all" ]; then
    MODE="all"
elif [ "$#" -gt 0 ]; then
    echo "Usage: tools/preflight.sh [--all]" >&2
    exit 2
fi

cd "$(git rev-parse --show-toplevel)" || exit 2

errors=0
fail() { printf '  \033[31m✗\033[0m %s\n' "$1"; errors=$((errors + 1)); }
warn() { printf '  \033[33m!\033[0m %s\n' "$1"; }
section() { printf '\033[1m%s\033[0m\n' "$1"; }

# Read a file as it is in the index (what will be committed).
staged_cat() { git show ":$1" 2>/dev/null; }

# All tracked paths as they will be after this commit.
INDEX_FILES="$(git -c core.quotepath=false ls-files)"

if [ "$MODE" = "all" ]; then
    CHANGED_FILES="$INDEX_FILES"
else
    CHANGED_FILES="$(git -c core.quotepath=false diff --cached --name-only --diff-filter=ACMR)"
fi

# ---------------------------------------------------------------- 1. .meta
section "1. .meta files"
meta_errors=$(
    printf '%s\n' "$INDEX_FILES" | awk '
        /^Assets\// {
            # Unity ignores hidden files (.gitkeep) and names ending with ~,
            # but the folders holding them still need a .meta.
            hidden = ($0 ~ /\/\./ || $0 ~ /~(\/|$)/)
            if (!hidden && $0 ~ /\.meta$/) { meta[substr($0, 1, length($0) - 5)] = 1; next }
            if (!hidden) asset[$0] = 1
            p = $0
            while (match(p, /\/[^\/]*$/)) {
                p = substr(p, 1, RSTART - 1)
                if (p == "Assets") break
                if (p !~ /\/\./ && p !~ /~$/) asset[p] = 1
            }
        }
        END {
            for (a in asset) if (!(a in meta)) print "missing .meta: " a ".meta"
            for (m in meta) if (!(m in asset)) print "orphan\t" m ".meta"
        }' | sort
)
if [ -n "$meta_errors" ]; then
    while IFS= read -r line; do
        case "$line" in
            orphan*)
                m="${line#orphan	}"
                # Git cannot store empty folders, so a folder .meta without files is only a warning.
                if staged_cat "$m" | grep -q '^folderAsset: yes'; then
                    warn "empty folder, .meta has nothing to describe: $m (delete it or add files to the folder)"
                else
                    fail "orphan .meta (asset not in repo): $m"
                fi ;;
            *) fail "$line" ;;
        esac
    done <<< "$meta_errors"
fi

# ---------------------------------------------------- 2. Build Settings scenes
section "2. Build Settings scenes"
BUILD_SETTINGS="ProjectSettings/EditorBuildSettings.asset"
# In staged mode only when Build Settings or a scene is part of the commit,
# so a scene someone else forgot to push does not block unrelated commits.
check_scenes=1
if [ "$MODE" = "staged" ] && ! git -c core.quotepath=false diff --cached --name-only | grep -qE '(^ProjectSettings/EditorBuildSettings\.asset|\.unity)$'; then
    check_scenes=0
fi
if [ "$check_scenes" = 1 ] && printf '%s\n' "$INDEX_FILES" | grep -qxF "$BUILD_SETTINGS"; then
    while IFS= read -r scene; do
        [ -z "$scene" ] && continue
        printf '%s\n' "$INDEX_FILES" | grep -qxF "$scene" \
            || fail "scene in Build Settings but not in repo: $scene"
    done <<< "$(staged_cat "$BUILD_SETTINGS" | sed -n 's/^ *path: *//p' | tr -d '\r')"
fi

# ------------------------------------------------------------ 3. Unity version
section "3. Unity version"
version="$(staged_cat ProjectSettings/ProjectVersion.txt | sed -n 's/^m_EditorVersion: *//p' | tr -d '\r')"
if [ "$version" != "$EXPECTED_UNITY_VERSION" ]; then
    fail "ProjectVersion.txt says '$version', expected '$EXPECTED_UNITY_VERSION' (change EXPECTED_UNITY_VERSION in tools/preflight.sh if the upgrade is intended)"
fi

# --------------------------------------------------- 4. Forbidden folders
section "4. Unity cache and build folders"
bad_paths="$(printf '%s\n' "$INDEX_FILES" \
    | grep -E '^(Library|Temp|Logs|UserSettings|obj|Build|Builds|MemoryCaptures)/' | head -20)"
if [ -n "$bad_paths" ]; then
    while IFS= read -r p; do fail "should not be committed: $p"; done <<< "$bad_paths"
fi

# Text-like files for checks 5 and 6.
TEXT_RE='\.(cs|shader|cginc|hlsl|compute|md|txt|json|asmdef|asmref|inputactions|uss|uxml|xml|yml|yaml|sh|editorconfig|gitattributes|gitignore|unity|prefab|asset|mat|meta|controller|anim|overrideController|physicMaterial|mixer|lighting)$'

# Checks 5 and 6 share one pass over the text files: every blob is read from the
# index by a single "git cat-file --batch" and scanned by a single perl process,
# instead of spawning git/grep/iconv for every file. Results are printed later
# under the original section headers, in the original order.
TEXT_FILES="$(printf '%s\n' "$CHANGED_FILES" | grep -E "$TEXT_RE")"
utf8_bad=""
conflict_bad=""
preflight_list=""
if [ -n "$TEXT_FILES" ] && command -v perl >/dev/null 2>&1; then
    # Pass the file list through a temp file: it can be too long for a command line on Windows.
    preflight_list="$(mktemp)"
    trap 'rm -f "$preflight_list"' EXIT
    printf '%s\n' "$TEXT_FILES" > "$preflight_list"
    scan="$(printf '%s\n' "$TEXT_FILES" | sed 's/^/:/' \
        | git cat-file --batch \
        | perl -e '
            use strict;
            use warnings;
            use Encode ();
            binmode STDIN;
            binmode STDOUT;
            # File names in the same order as the ":path" lines fed to cat-file.
            open(my $lfh, q{<}, $ARGV[0]) or die "preflight: cannot read $ARGV[0]: $!";
            my @names = <$lfh>;
            close $lfh;
            chomp @names;
            my $i = 0;
            while (defined(my $header = <STDIN>)) {
                my $name = $names[$i++];
                $name = "?" unless defined $name;
                if ($header =~ / missing\n\z/) { next; }
                my ($size) = $header =~ / (\d+)\n\z/;
                defined $size or die "preflight: unexpected cat-file output: $header";
                my $content = "";
                my $got = 0;
                while ($got < $size) {
                    my $n = read(STDIN, my $buf, $size - $got);
                    last unless $n;
                    $content .= $buf;
                    $got += $n;
                }
                read(STDIN, my $lf, 1);    # newline after the object
                my $valid = eval { Encode::decode("UTF-8", $content, Encode::FB_CROAK | Encode::LEAVE_SRC); 1 };
                print "U\t$name\n" unless $valid;
                print "C\t$name\n" if $content =~ /^(?:<<<<<<< |>>>>>>> |=======\r?$)/m;
            }
        ' "$preflight_list")"
    utf8_bad="$(printf '%s\n' "$scan" | sed -n 's/^U\t//p')"
    conflict_bad="$(printf '%s\n' "$scan" | sed -n 's/^C\t//p')"
else
    # Fallback without perl: the original per-file loop.
    while IFS= read -r f; do
        [ -z "$f" ] && continue
        if ! staged_cat "$f" | iconv -f UTF-8 -t UTF-8 >/dev/null 2>&1; then
            utf8_bad="${utf8_bad:+$utf8_bad$'\n'}$f"
        fi
        if staged_cat "$f" | grep -qE '^(<<<<<<< |>>>>>>> |=======$)'; then
            conflict_bad="${conflict_bad:+$conflict_bad$'\n'}$f"
        fi
    done <<< "$TEXT_FILES"
fi

# ------------------------------------------------------------- 5. UTF-8
section "5. UTF-8 encoding"
if [ -n "$utf8_bad" ]; then
    while IFS= read -r f; do
        fail "not UTF-8 (re-save as UTF-8): $f"
    done <<< "$utf8_bad"
fi

# -------------------------------------------------- 6. Conflict markers
section "6. Merge conflict markers"
if [ -n "$conflict_bad" ]; then
    while IFS= read -r f; do
        fail "conflict markers left in: $f"
    done <<< "$conflict_bad"
fi

# ------------------------------------------------------- 7. Large files
section "7. Large files outside Git LFS"
max_bytes=$((MAX_FILE_MB * 1024 * 1024))
if [ -n "$CHANGED_FILES" ]; then
    # One check-attr call finds the files NOT stored in Git LFS, then one
    # batch-check call returns the index blob size of each of them.
    non_lfs=""
    if command -v perl >/dev/null 2>&1; then
        non_lfs="$(printf '%s\n' "$CHANGED_FILES" | tr '\n' '\0' \
            | git check-attr -z --stdin filter \
            | perl -e '
                binmode STDIN;
                binmode STDOUT;
                local $/ = "\0";
                while (defined(my $path = <STDIN>)) {
                    my $attr = <STDIN>;
                    my $value = <STDIN>;
                    $path =~ s/\0\z//;
                    $value = "" unless defined $value;
                    $value =~ s/\0\z//;
                    print "$path\n" unless $value eq "lfs";
                }
            ')"
    else
        while IFS= read -r f; do
            [ -z "$f" ] && continue
            [ "$(git check-attr filter -- "$f" | sed 's/.*: //')" = "lfs" ] && continue
            non_lfs="${non_lfs:+$non_lfs$'\n'}$f"
        done <<< "$CHANGED_FILES"
    fi
    if [ -n "$non_lfs" ]; then
        sizes="$(printf '%s\n' "$non_lfs" | sed 's/^/:/' | git cat-file --batch-check)"
        large="$(paste -d '\t' <(printf '%s\n' "$non_lfs") <(printf '%s\n' "$sizes") \
            | awk -F '\t' -v max="$max_bytes" '
                {
                    size = 0
                    if ($2 !~ / missing$/) { split($2, a, " "); size = a[3] + 0 }
                    if (size > max) printf "%s\t%d\n", $1, int(size / 1024 / 1024)
                }')"
        if [ -n "$large" ]; then
            while IFS=$'\t' read -r f mb; do
                fail "$f is $mb MB and not in Git LFS (add its extension to .gitattributes)"
            done <<< "$large"
        fi
    fi
fi

# -------------------------------------- 8. Player locomotion controller
section "8. Player locomotion controller"
LOCOMOTION_CONTROLLER="Assets/Resources/Animations/PlayerLocomotion.controller"
UAL1_FBX="Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx"
LOCOMOTION_SOURCES="
Assets/Scripts/Editor/PlayerLocomotionControllerBuilder.cs
Assets/Scripts/Editor/PlayerJumpAnimationControllerBuilder.cs
Assets/Scripts/Editor/PlayerSitAnimationControllerBuilder.cs
$UAL1_FBX
${UAL1_FBX}.meta
"
index_has() { printf '%s\n' "$INDEX_FILES" | grep -qxF "$1"; }
changed_has() { printf '%s\n' "$CHANGED_FILES" | grep -qxF "$1"; }

if index_has "$LOCOMOTION_CONTROLLER" || index_has "Assets/Scripts/Editor/PlayerLocomotionControllerBuilder.cs"; then
    if ! index_has "$LOCOMOTION_CONTROLLER"; then
        fail "missing generated controller: $LOCOMOTION_CONTROLLER"
    else
        controller_yaml="$(staged_cat "$LOCOMOTION_CONTROLLER")"
        for marker in \
            "m_Name: Locomotion" \
            "m_Name: Jump Start" \
            "m_Name: Jump Loop" \
            "m_Name: Sitting Enter" \
            "m_Name: Sitting Idle" \
            "m_Name: Sitting Exit" \
            "m_Name: Speed" \
            "m_Name: IsGrounded"
        do
            printf '%s\n' "$controller_yaml" | grep -qF "$marker" \
                || fail "$LOCOMOTION_CONTROLLER is missing '$marker' (rebuild via Tools/Voting Sim/Animations and commit the controller)"
        done
    fi

    if [ "$MODE" = "staged" ]; then
        sources_changed=0
        while IFS= read -r src; do
            [ -z "$src" ] && continue
            changed_has "$src" && sources_changed=1
        done <<< "$LOCOMOTION_SOURCES"
        if [ "$sources_changed" = 1 ] && ! changed_has "$LOCOMOTION_CONTROLLER"; then
            fail "locomotion builders or UAL1 FBX changed, but $LOCOMOTION_CONTROLLER is not in this commit (open Unity so the builders regenerate it, then stage the controller)"
        fi
    fi
fi

echo
if [ "$errors" -gt 0 ]; then
    printf '\033[31mPreflight failed: %d problem(s).\033[0m\n' "$errors"
    [ "$MODE" = "staged" ] && echo "Fix them and commit again (git commit --no-verify skips the check in an emergency)."
    exit 1
fi
printf '\033[32mPreflight passed.\033[0m\n'
