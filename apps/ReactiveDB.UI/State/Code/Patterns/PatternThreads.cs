// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>Places in a regular expression that are followed at the same time, with the preferred ones first.</summary>
/// <param name="steps">Compiled steps.</param>
internal sealed class PatternThreads(PatternStep[] steps)
{
    /// <summary>Places that read a character or end with a match, with the offsets of their groups.</summary>
    private readonly List<(int Address, int[] Groups)> _threads = [];

    /// <summary>Whether a step was reached at the present character.</summary>
    private readonly bool[] _reached = new bool[steps.Length];

    /// <summary>Steps marked in <see cref="_reached"/>.</summary>
    private readonly List<int> _marked = [];

    /// <summary>Steps that still have to be followed.</summary>
    private readonly Stack<(int Address, int[] Groups)> _open = [];

    /// <summary>Gets the number of places.</summary>
    internal int Count => _threads.Count;

    /// <summary>Gets the steps that read a character or end with a match.</summary>
    internal IReadOnlyList<int> Addresses => _threads.ConvertAll(static thread => thread.Address);

    /// <summary>Forgets every place.</summary>
    internal void Clear()
    {
        _threads.Clear();
        foreach (var address in _marked)
        {
            _reached[address] = false;
        }

        _marked.Clear();
    }

    /// <summary>Follows the expression from a step to the next characters.</summary>
    /// <param name="address">Step.</param>
    /// <param name="groups">Offsets of the groups.</param>
    /// <param name="text">Text.</param>
    /// <param name="offset">Present offset.</param>
    internal void Add(int address, int[] groups, string text, int offset)
    {
        _open.Push((address, groups));
        while (_open.TryPop(out var place))
        {
            if (_reached[place.Address])
            {
                continue;
            }

            Mark(place.Address);
            Follow(place.Address, place.Groups, text, offset);
        }
    }

    /// <summary>Follows the expression from a step without a text. Conditions end a path, because they can hold without a character.</summary>
    /// <param name="address">Step.</param>
    internal void AddEvery(int address)
    {
        _open.Push((address, []));
        while (_open.TryPop(out var place))
        {
            if (_reached[place.Address])
            {
                continue;
            }

            Mark(place.Address);
            var step = steps[place.Address];
            if (step.Operation is PatternOperation.Split)
            {
                _open.Push((place.Address + step.Second, []));
            }

            if (step.Operation is PatternOperation.Split or PatternOperation.Jump or PatternOperation.Save)
            {
                _open.Push((place.Address + (step.Operation is PatternOperation.Save ? 1 : step.First), []));
                continue;
            }

            _threads.Add(place);
        }
    }

    /// <summary>Reads one character.</summary>
    /// <param name="next">Receives the places after the character.</param>
    /// <param name="text">Text.</param>
    /// <param name="offset">Offset of the character.</param>
    /// <returns>Offsets of a match that ends before the character, or null. Less preferred places are not followed then.</returns>
    internal int[]? Advance(PatternThreads next, string text, int offset)
    {
        foreach (var (address, groups) in _threads)
        {
            var step = steps[address];
            if (step.Operation is PatternOperation.Match)
            {
                groups[1] = offset;
                return groups;
            }

            if (offset < text.Length && step.Set!.Accepts(text[offset]))
            {
                next.Add(address + 1, groups, text, offset + 1);
            }
        }

        return null;
    }

    /// <summary>Compares a condition with its surroundings.</summary>
    /// <param name="operation">Condition.</param>
    /// <param name="text">Text.</param>
    /// <param name="offset">Present offset.</param>
    /// <returns>Whether it holds.</returns>
    private static bool Holds(PatternOperation operation, string text, int offset)
    {
        var isAfterWord = offset > 0 && PatternSet.IsKind('w', text[offset - 1]);
        var isBeforeWord = offset < text.Length && PatternSet.IsKind('w', text[offset]);
        return operation switch
        {
            PatternOperation.LineStart => offset == 0 || text[offset - 1] is '\n',
            PatternOperation.LineEnd => offset == text.Length || text[offset] is '\n',
            PatternOperation.Boundary => isAfterWord != isBeforeWord,
            _ => isAfterWord == isBeforeWord,
        };
    }

    /// <summary>Remembers that a step was reached.</summary>
    /// <param name="address">Step.</param>
    private void Mark(int address)
    {
        _reached[address] = true;
        _marked.Add(address);
    }

    /// <summary>Follows one step.</summary>
    /// <param name="address">Step.</param>
    /// <param name="groups">Offsets of the groups.</param>
    /// <param name="text">Text.</param>
    /// <param name="offset">Present offset.</param>
    private void Follow(int address, int[] groups, string text, int offset)
    {
        var step = steps[address];
        switch (step.Operation)
        {
            case PatternOperation.Read or PatternOperation.Match:
                {
                    _threads.Add((address, groups));
                    break;
                }

            case PatternOperation.Jump:
                {
                    _open.Push((address + step.First, groups));
                    break;
                }

            case PatternOperation.Split:
                {
                    // The preferred place is pushed last, because the latest one is followed first.
                    _open.Push((address + step.Second, groups));
                    _open.Push((address + step.First, groups));
                    break;
                }

            case PatternOperation.Save:
                {
                    var saved = (int[])groups.Clone();
                    saved[step.First] = offset;
                    _open.Push((address + 1, saved));
                    break;
                }

            default:
                {
                    if (Holds(step.Operation, text, offset))
                    {
                        _open.Push((address + 1, groups));
                    }

                    break;
                }
        }
    }
}
