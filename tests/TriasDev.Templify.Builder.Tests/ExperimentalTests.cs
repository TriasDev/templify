// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>The builder packages are a preview: using their API reports TPLB001 until the consumer opts in.</summary>
public sealed class ExperimentalTests
{
    [Theory]
    [InlineData(typeof(TemplateBuilder))]
    [InlineData(typeof(Testing.TemplateVerifier))]
    public void Assembly_IsExperimental(Type type)
    {
        ExperimentalAttribute attribute = Assert.Single(type.Assembly.GetCustomAttributes<ExperimentalAttribute>());
        Assert.Equal("TPLB001", attribute.DiagnosticId);
        Assert.EndsWith("template-builder.md#preview-status", attribute.UrlFormat, StringComparison.Ordinal);
    }
}
