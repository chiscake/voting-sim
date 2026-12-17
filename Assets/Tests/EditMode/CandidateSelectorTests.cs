using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class CandidateSelectorTests
{
    private static CandidateData Make(string id)
    {
        var c = ScriptableObject.CreateInstance<CandidateData>();
        c.EditorSetStub(id, id, null, "bio-" + id);
        return c;
    }

    [Test]
    public void Select_ReturnsExactCount_WhenPoolLarger()
    {
        var pool = new List<CandidateData> { Make("a"), Make("b"), Make("c"), Make("d") };
        var result = CandidateSelector.Select(pool, 3, new System.Random(1));
        Assert.AreEqual(3, result.Count);
    }

    [Test]
    public void Select_ReturnsSubsetOfPool_NoDuplicates()
    {
        var pool = new List<CandidateData> { Make("a"), Make("b"), Make("c"), Make("d") };
        var result = CandidateSelector.Select(pool, 3, new System.Random(42));
        CollectionAssert.IsSubsetOf(result, pool);
        Assert.AreEqual(result.Count, new HashSet<CandidateData>(result).Count);
    }

    [Test]
    public void Select_IsDeterministic_ForSameSeed()
    {
        var pool = new List<CandidateData> { Make("a"), Make("b"), Make("c"), Make("d"), Make("e") };
        var a = CandidateSelector.Select(pool, 3, new System.Random(7));
        var b = CandidateSelector.Select(pool, 3, new System.Random(7));
        CollectionAssert.AreEqual(a, b);
    }

    [Test]
    public void Select_Throws_WhenCountNegative()
    {
        var pool = new List<CandidateData> { Make("a") };
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CandidateSelector.Select(pool, -1, new System.Random(0)));
    }

    [Test]
    public void Select_Throws_WhenCountExceedsPool()
    {
        var pool = new List<CandidateData> { Make("a"), Make("b") };
        Assert.Throws<ArgumentException>(() =>
            CandidateSelector.Select(pool, 3, new System.Random(0)));
    }

    [Test]
    public void Select_Throws_WhenPoolNullOrContainsNull()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CandidateSelector.Select(null, 1, new System.Random(0)));

        var pool = new List<CandidateData> { Make("a"), null };
        Assert.Throws<ArgumentException>(() =>
            CandidateSelector.Select(pool, 1, new System.Random(0)));
    }

    [Test]
    public void Select_AllowsZeroCount_ReturnsEmpty()
    {
        var pool = new List<CandidateData> { Make("a") };
        var result = CandidateSelector.Select(pool, 0, new System.Random(0));
        Assert.AreEqual(0, result.Count);
    }
}
