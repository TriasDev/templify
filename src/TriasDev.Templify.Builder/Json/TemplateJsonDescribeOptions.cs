// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>What <see cref="TemplateJson.Describe"/> adds to the format's vocabulary.</summary>
public sealed class TemplateJsonDescribeOptions
{
    /// <summary>Gets the host's registered components, listed with their parameters; null for none.</summary>
    public ComponentCatalog? Components { get; init; }

    /// <summary>Gets the data the templates read, listed with its paths; null for none.</summary>
    public DataCatalog? Data { get; init; }
}
