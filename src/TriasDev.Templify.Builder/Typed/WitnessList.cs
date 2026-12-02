// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Collections;

namespace TriasDev.Templify.Builder;

/// <summary>
/// A collection of witness data: every index below <see cref="Count"/> reads the one shared item, and enumerating it
/// gives that item once. The engine indexes through <see cref="IList"/> and loops through <see cref="IEnumerable"/>,
/// so <c>lines[999].name</c> resolves while every loop runs once: witness data stays linear in the contract, and a fill
/// with it linear in the template, whatever indexes and nested loops it has (#302).
/// </summary>
internal sealed class WitnessList : IList
{
    private readonly object? _item;

    public WitnessList(object? item, int count)
    {
        _item = item;
        Count = Math.Max(1, count);
    }

    // Count is public, as on List<T>: a template may read it. The other members are explicit, so a path cannot read a
    // name (SyncRoot, IsReadOnly) that real data's lists do not offer.
    public int Count { get; }

    bool IList.IsFixedSize => true;

    bool IList.IsReadOnly => true;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    public object? this[int index]
    {
        get => index >= 0 && index < Count ? _item : throw new ArgumentOutOfRangeException(nameof(index));
        set => throw new NotSupportedException();
    }

    public IEnumerator GetEnumerator()
    {
        yield return _item;
    }

    public int Add(object? value) => throw new NotSupportedException();

    public void Clear() => throw new NotSupportedException();

    public bool Contains(object? value) => Equals(value, _item);

    public int IndexOf(object? value) => Contains(value) ? 0 : -1;

    public void Insert(int index, object? value) => throw new NotSupportedException();

    public void Remove(object? value) => throw new NotSupportedException();

    public void RemoveAt(int index) => throw new NotSupportedException();

    public void CopyTo(Array array, int index) => array.SetValue(_item, index);
}
