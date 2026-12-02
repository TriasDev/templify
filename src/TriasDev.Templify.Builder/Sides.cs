// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder;

/// <summary>Sides of a cell or table, combinable: <c>Sides.Top | Sides.Bottom</c>.</summary>
[Flags]
public enum Sides
{
    /// <summary>No side.</summary>
    None = 0,

    /// <summary>The top side.</summary>
    Top = 1,

    /// <summary>The right side.</summary>
    Right = 2,

    /// <summary>The bottom side.</summary>
    Bottom = 4,

    /// <summary>The left side.</summary>
    Left = 8,

    /// <summary>All four sides.</summary>
    All = Top | Right | Bottom | Left,
}
