"""Prepare Shared passport textures from the Art/Source references.

Cover: keep every art pixel untouched. Only the white paper margin that is connected to
the image border (outside the rounded cover) is recoloured navy, then the image is
upscaled 2x with Lanczos so sampling stays crisp at close range.
Inner page: same 2x upscale, no recolouring.

Run:  python3 Art/Source/Shared/Models/prepare_passport_textures.py
"""

from __future__ import annotations

import os

import numpy as np
from PIL import Image, ImageFilter

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
SRC_COVER = os.path.join(REPO, "Art/Source/Shared/Textures/PassportCover.jpg")
SRC_INNER = os.path.join(REPO, "Art/Source/Shared/Textures/PassportInnerLastPage.jpg")
OUT_COVER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportCover.png")
OUT_INNER = os.path.join(REPO, "Assets/Art/Shared/Textures/T_PassportInnerPage.png")

NAVY = (30, 46, 106)
UPSCALE = 2


def border_connected_white(rgb: np.ndarray, threshold: int = 215) -> np.ndarray:
    """Boolean mask of near-white pixels reachable from the image border."""
    h, w, _ = rgb.shape
    white = (rgb.min(axis=2) >= threshold)
    mask = np.zeros((h, w), dtype=bool)
    stack = []
    for x in range(w):
        for y in (0, h - 1):
            if white[y, x] and not mask[y, x]:
                mask[y, x] = True
                stack.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if white[y, x] and not mask[y, x]:
                mask[y, x] = True
                stack.append((y, x))
    while stack:
        y, x = stack.pop()
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            ny, nx = y + dy, x + dx
            if 0 <= ny < h and 0 <= nx < w and white[ny, nx] and not mask[ny, nx]:
                mask[ny, nx] = True
                stack.append((ny, nx))
    return mask


def build_cover() -> None:
    img = Image.open(SRC_COVER).convert("RGB")
    rgb = np.asarray(img).copy()
    mask = border_connected_white(rgb)
    # Grow by 2 px so JPEG/AA halo outside the rounded corner is also navy.
    grown = Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(5))
    mask = np.asarray(grown) > 0
    rgb[mask] = NAVY
    out = Image.fromarray(rgb)
    w, h = out.size
    out = out.resize((w * UPSCALE, ((h * UPSCALE + 3) // 4) * 4), Image.LANCZOS)
    out = out.filter(ImageFilter.UnsharpMask(radius=1.2, percent=60, threshold=2))
    out.save(OUT_COVER, optimize=True)
    print("cover", img.size, "->", out.size)


def build_inner() -> None:
    img = Image.open(SRC_INNER).convert("RGB")
    w, h = img.size
    out = img.resize((((w * UPSCALE) + 3) // 4 * 4, h * UPSCALE), Image.LANCZOS)
    out.save(OUT_INNER, optimize=True)
    print("inner", img.size, "->", out.size)


if __name__ == "__main__":
    build_cover()
    build_inner()
