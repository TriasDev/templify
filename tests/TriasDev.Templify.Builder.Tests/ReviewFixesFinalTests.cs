// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Tests;

/// <summary>Findings of the final review before the merge into main (2026-12-01).</summary>
public sealed class ReviewFixesFinalTests
{
    private static readonly TemplatePath _total = TemplatePath.Root("total");

    [Theory]
    [InlineData(19.99, "total > 19.99")]
    [InlineData(0.1, "total > 0.1")]
    [InlineData(-2.5, "total > -2.5")]
    [InlineData(1234567.125, "total > 1234567.125")]
    [InlineData(1e20, "total > 100000000000000000000")]
    [InlineData(0.0000001, "total > 0.0000001")]
    [InlineData(3, "total > 3")]
    public void NumberInACondition_IsItsShortestDecimalText(double value, string expected)
    {
        // .NET 11 converts double to decimal exactly (19.99 → 19.989999999999998436805981328), .NET 10 rounded: the
        // condition text, and so the template's bytes and the exported JSON, differed by runtime.
        Assert.Equal(expected, _total.Gt(value).ToString());
    }
}
