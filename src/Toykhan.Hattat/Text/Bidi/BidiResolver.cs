using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Text.Bidi;

/// <summary>
/// The Unicode Bidirectional Algorithm (UAX #9, Unicode 17.0.0) on arrays of Bidi_Class values: the paragraph level and
/// the resolved embedding levels of the characters of one paragraph (rules P2 to I2), and, for one line of it, the
/// reset of the levels of whitespace (L1) and the visual order (L2). The rules of the report are named in the comments.
/// Every pass is linear in the number of characters and the work is done with arrays; nothing is recursive, so a
/// paragraph of any length and any nesting resolves.
/// </summary>
internal static class BidiResolver
{
    // BD2 and X1: the deepest explicit embedding level.
    private const int MaxDepth = 125;

    // BD16: the number of opening brackets that wait for their closing bracket at one time.
    private const int MaxBracketDepth = 63;

    // The level that stands for a character that rule X9 removes.
    private const sbyte Removed = -1;

    /// <summary>
    /// Resolves the levels of the characters of one paragraph (rules P2 and P3, X1 to X10, W1 to W7, N0 to N2, I1 and I2).
    /// A paragraph separator inside the text ends all embeddings and isolates (X8) but does not start a new paragraph:
    /// the text is one paragraph with one level, which is the level of the text before the first separator when
    /// <paramref name="direction"/> is <see cref="TextDirection.Auto"/>.
    /// </summary>
    /// <param name="classes">The original Bidi_Class of each character (a code point, not a UTF-16 code unit).</param>
    /// <param name="brackets">
    /// The identity of the paired bracket of each character, 0 for a character that is none: +n for an opening bracket
    /// and -n for a closing one that closes the pair n. The brackets that are canonically equivalent, U+2329 and U+3008
    /// (opening) and U+232A and U+3009 (closing), are of one pair, so they share their n.
    /// </param>
    /// <param name="direction">The direction of the paragraph, or <see cref="TextDirection.Auto"/> to take it from the text.</param>
    /// <param name="levels">
    /// Receives the resolved level of each character, 0 to 126; -1 for the characters that rule X9 removes: the
    /// embedding and override controls RLE, LRE, RLO and LRO, PDF, and BN.
    /// </param>
    /// <returns>The paragraph embedding level, 0 or 1.</returns>
    /// <exception cref="ArgumentException">The three arrays do not have the same length.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not one of the defined values.</exception>
    public static int ResolveLevels(ReadOnlySpan<BidiClass> classes, ReadOnlySpan<int> brackets, TextDirection direction, Span<sbyte> levels)
    {
        if (direction is not (TextDirection.Auto or TextDirection.LeftToRight or TextDirection.RightToLeft))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "The direction must be Auto, LeftToRight or RightToLeft.");
        }

        if (brackets.Length != classes.Length)
        {
            throw new ArgumentException("There must be one bracket identity for each character.", nameof(brackets));
        }

        if (levels.Length != classes.Length)
        {
            throw new ArgumentException("There must be one level for each character.", nameof(levels));
        }

        if (classes.IsEmpty)
        {
            return direction == TextDirection.RightToLeft ? 1 : 0;
        }

        return new Resolution(classes, brackets, direction, levels).Run();
    }

    /// <summary>
    /// Rule L1 for one line: the levels of segment separators and paragraph separators, of the whitespace and isolate
    /// formatting characters before them, and of those at the end of the line, are set to the paragraph level. The
    /// original classes decide, not the resolved ones. Characters that rule X9 removes (level -1) keep their level and
    /// do not interrupt a sequence of whitespace; a character of one of those classes that has a level (as in
    /// <see cref="BidiParagraph.Levels"/>) is part of the sequence like any whitespace.
    /// </summary>
    /// <param name="originalClasses">The original Bidi_Class of each character of the paragraph.</param>
    /// <param name="paragraphLevel">The paragraph level.</param>
    /// <param name="start">The index of the first character of the line.</param>
    /// <param name="length">The number of characters of the line.</param>
    /// <param name="levels">The levels of the characters of the paragraph; those of the line are changed.</param>
    /// <exception cref="ArgumentException"><paramref name="originalClasses"/> and <paramref name="levels"/> differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The line is not inside the paragraph, or the paragraph level is not 0 to 125.</exception>
    public static void ResetWhitespaceLevels(ReadOnlySpan<BidiClass> originalClasses, int paragraphLevel, int start, int length, Span<sbyte> levels)
    {
        if (levels.Length != originalClasses.Length)
        {
            throw new ArgumentException("There must be one level for each character.", nameof(levels));
        }

        if ((uint)paragraphLevel > MaxDepth)
        {
            throw new ArgumentOutOfRangeException(nameof(paragraphLevel), paragraphLevel, "The paragraph level must be 0 to 125.");
        }

        if (start < 0 || length < 0 || start > originalClasses.Length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "The line must be inside the paragraph.");
        }

        // Backwards from the end of the line: the whitespace there is reset, and so is whitespace before a separator.
        var resetting = true;
        for (var i = start + length - 1; i >= start; i--)
        {
            var type = originalClasses[i];
            if (type is BidiClass.B or BidiClass.S)
            {
                levels[i] = (sbyte)paragraphLevel;
                resetting = true;
            }
            else if (type is BidiClass.WS or BidiClass.FSI or BidiClass.LRI or BidiClass.RLI or BidiClass.PDI || IsRemoved(type))
            {
                if (resetting && levels[i] != Removed)
                {
                    levels[i] = (sbyte)paragraphLevel;
                }
            }
            else
            {
                resetting = false;
            }
        }
    }

    /// <summary>
    /// Rule L2 for one line: the visual order of its characters. From the highest level to the lowest odd level, every
    /// run of characters at that level or higher is reversed. The characters that rule X9 removes (level -1) are not
    /// part of the order and do not split a run: the order of the levels [1, -1, 1] is 2, 0.
    /// </summary>
    /// <param name="levels">The levels of the characters of the line, in logical order.</param>
    /// <param name="order">
    /// Receives, for each visual position from the left, the index in <paramref name="levels"/> of the character shown
    /// there. It has exactly as many elements as there are levels that are not -1.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="order"/> does not have one element for each level that is not -1.</exception>
    public static void ReorderVisual(ReadOnlySpan<sbyte> levels, Span<int> order)
    {
        var kept = 0;
        var highest = 0;
        var lowestOdd = int.MaxValue;
        foreach (var level in levels)
        {
            if (level < 0)
            {
                continue;
            }

            kept++;
            highest = Math.Max(highest, level);
            if ((level & 1) != 0)
            {
                lowestOdd = Math.Min(lowestOdd, level);
            }
        }

        if (order.Length != kept)
        {
            throw new ArgumentException("There must be one element in the order for each level that is not -1.", nameof(order));
        }

        var count = 0;
        for (var i = 0; i < levels.Length; i++)
        {
            if (levels[i] >= 0)
            {
                order[count++] = i;
            }
        }

        // Without an odd level every level is even: all the text is left to right and nothing is turned around.
        for (var level = highest; level >= lowestOdd; level--)
        {
            var position = 0;
            while (position < count)
            {
                if (levels[order[position]] < level)
                {
                    position++;
                    continue;
                }

                var end = position + 1;
                while (end < count && levels[order[end]] >= level)
                {
                    end++;
                }

                order.Slice(position, end - position).Reverse();
                position = end;
            }
        }
    }

    // The characters that rule X9 removes: the embedding and override controls, PDF and the boundary neutral.
    private static bool IsRemoved(BidiClass type) =>
        type is BidiClass.BN or BidiClass.LRE or BidiClass.RLE or BidiClass.LRO or BidiClass.RLO or BidiClass.PDF;

    private static bool IsIsolateInitiator(BidiClass type) => type is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI;

    // NI of rules N1 and N2: the neutrals and the isolate formatting characters.
    private static bool IsNeutral(BidiClass type) =>
        type is BidiClass.B or BidiClass.S or BidiClass.WS or BidiClass.ON
            or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI;

    // X2 to X5c: the least odd level greater than the level, or the least even one.
    private static int NextLevel(int level, bool rightToLeft) => rightToLeft ? (level + 1) | 1 : (level + 2) & ~1;

    // The state of one paragraph while it is resolved. Every array has one element for each character.
    private ref struct Resolution
    {
        // The values of the first-strong table (P2).
        private const byte NoStrong = 0;
        private const byte StrongLeft = 1;
        private const byte StrongRight = 2;

        // The directional override status of an entry of the directional status stack (X1).
        private const byte NoOverride = 0;
        private const byte OverrideLeft = 1;
        private const byte OverrideRight = 2;

        private readonly ReadOnlySpan<BidiClass> classes;
        private readonly ReadOnlySpan<int> brackets;
        private readonly TextDirection direction;
        private readonly Span<sbyte> levels;
        private readonly int length;

        // The type of each character after rules X1 to X8: its original class, or L or R where an override applies (X6).
        private readonly BidiClass[] characterTypes;

        // The embedding level of each character after rules X1 to X8 (the level of a removed character is not used).
        private readonly byte[] embedding;

        // BD9: for an isolate initiator the index of its matching PDI, for a PDI the index of its initiator; -1 if none.
        private readonly int[] match;

        // The indices of the characters of the isolating run sequence that is being resolved, and their types.
        private readonly int[] sequence;
        private readonly BidiClass[] sequenceTypes;

        // P2: for each position the direction of the first strong character from there on, outside isolates; see ComputeFirstStrong.
        private byte[]? firstStrong;

        // N0: for the sequence that is being resolved, at the position of an opening bracket the position of its closing one.
        private int[]? pairEnds;

        private int paragraphLevel;
        private bool hasFirstStrongIsolate;
        private readonly bool hasBrackets;

        public Resolution(ReadOnlySpan<BidiClass> classes, ReadOnlySpan<int> brackets, TextDirection direction, Span<sbyte> levels)
        {
            this.classes = classes;
            this.brackets = brackets;
            this.direction = direction;
            this.levels = levels;
            length = classes.Length;
            characterTypes = new BidiClass[length];
            embedding = new byte[length];
            match = new int[length];
            sequence = new int[length];
            sequenceTypes = new BidiClass[length];
            hasBrackets = brackets.IndexOfAnyExcept(0) >= 0;
        }

        public int Run()
        {
            FindMatchingIsolates();
            if (direction == TextDirection.Auto || hasFirstStrongIsolate)
            {
                ComputeFirstStrong();
            }

            paragraphLevel = direction switch
            {
                TextDirection.LeftToRight => 0,
                TextDirection.RightToLeft => 1,
                _ => firstStrong![0] == StrongRight ? 1 : 0,
            };

            ResolveExplicitLevels();
            ResolveRuns();
            return paragraphLevel;
        }

        // BD9: the matching PDI of each isolate initiator. An initiator is matched with the first PDI after it that is not
        // matched with an initiator in between, which is the pairing of parentheses; a paragraph separator ends them all.
        private void FindMatchingIsolates()
        {
            // The stack of the initiators that wait for their PDI; the array of the sequences is not in use yet.
            var open = sequence;
            var depth = 0;
            for (var i = 0; i < length; i++)
            {
                var type = classes[i];
                match[i] = -1;
                if (IsIsolateInitiator(type))
                {
                    open[depth++] = i;
                    hasFirstStrongIsolate |= type == BidiClass.FSI;
                }
                else if (type == BidiClass.PDI)
                {
                    if (depth > 0)
                    {
                        var initiator = open[--depth];
                        match[initiator] = i;
                        match[i] = initiator;
                    }
                }
                else if (type == BidiClass.B)
                {
                    depth = 0;
                }
            }
        }

        // P2 for every position at once, from the end: firstStrong[i] is the direction of the first L, R or AL character at or
        // after i that is not inside an isolate that starts at or after i, and that comes before the PDI that ends the
        // isolate which i is in (or the end of the paragraph). Paragraph level (P2, P3) is firstStrong[0]; the direction
        // that an FSI takes (X5c) is firstStrong[i + 1], the sequence between the FSI and its matching PDI. Each position
        // is computed from a later one, so the whole table is one linear pass, however deep the isolates are nested.
        private void ComputeFirstStrong()
        {
            var table = new byte[length + 1];
            for (var i = length - 1; i >= 0; i--)
            {
                switch (classes[i])
                {
                    case BidiClass.L:
                        table[i] = StrongLeft;
                        break;
                    case BidiClass.R:
                    case BidiClass.AL:
                        table[i] = StrongRight;
                        break;
                    case BidiClass.LRI:
                    case BidiClass.RLI:
                    case BidiClass.FSI:
                        // What is inside the isolate is skipped, and the search goes on after its PDI; an isolate that has no PDI
                        // reaches the end of the paragraph.
                        table[i] = match[i] >= 0 ? table[match[i] + 1] : NoStrong;
                        break;
                    case BidiClass.PDI:
                        // The PDI of an isolate ends the search for what is inside; one without an initiator is a neutral.
                        table[i] = match[i] >= 0 ? NoStrong : table[i + 1];
                        break;
                    case BidiClass.B:
                        table[i] = NoStrong;
                        break;
                    default:
                        table[i] = table[i + 1];
                        break;
                }
            }

            firstStrong = table;
        }

        // X1 to X8, and X9: the embedding level of each character from the directional status stack, with the type changed
        // by an override; the characters that X9 removes get the level -1.
        private void ResolveExplicitLevels()
        {
            Span<StatusEntry> stack = stackalloc StatusEntry[MaxDepth + 2];
            var top = 0;
            stack[0] = new StatusEntry { Level = (byte)paragraphLevel };
            var overflowIsolates = 0;
            var overflowEmbeddings = 0;
            var validIsolates = 0;

            for (var i = 0; i < length; i++)
            {
                var type = classes[i];
                characterTypes[i] = type;

                switch (type)
                {
                    case BidiClass.RLE:
                    case BidiClass.LRE:
                    case BidiClass.RLO:
                    case BidiClass.LRO:
                    {
                        // X2 to X5.
                        levels[i] = Removed;
                        var level = NextLevel(stack[top].Level, type is BidiClass.RLE or BidiClass.RLO);
                        if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            var status = type == BidiClass.RLO ? OverrideRight : type == BidiClass.LRO ? OverrideLeft : NoOverride;
                            stack[++top] = new StatusEntry { Level = (byte)level, Override = status };
                        }
                        else if (overflowIsolates == 0)
                        {
                            overflowEmbeddings++;
                        }

                        break;
                    }

                    case BidiClass.RLI:
                    case BidiClass.LRI:
                    case BidiClass.FSI:
                    {
                        // X5a to X5c: the initiator is at the level and has the override of the entry it is in.
                        var entry = stack[top];
                        Assign(i, entry);
                        var rightToLeft = type == BidiClass.RLI || (type == BidiClass.FSI && firstStrong![i + 1] == StrongRight);
                        var level = NextLevel(entry.Level, rightToLeft);
                        if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            validIsolates++;
                            stack[++top] = new StatusEntry { Level = (byte)level, Isolate = true };
                        }
                        else
                        {
                            overflowIsolates++;
                        }

                        break;
                    }

                    case BidiClass.PDI:
                        // X6a.
                        if (overflowIsolates > 0)
                        {
                            overflowIsolates--;
                        }
                        else if (validIsolates > 0)
                        {
                            overflowEmbeddings = 0;
                            while (!stack[top].Isolate)
                            {
                                top--;
                            }

                            top--;
                            validIsolates--;
                        }

                        Assign(i, stack[top]);
                        break;

                    case BidiClass.PDF:
                        // X7.
                        levels[i] = Removed;
                        if (overflowIsolates > 0)
                        {
                            // The PDF is inside an overflow isolate and does nothing.
                        }
                        else if (overflowEmbeddings > 0)
                        {
                            overflowEmbeddings--;
                        }
                        else if (!stack[top].Isolate && top >= 1)
                        {
                            top--;
                        }

                        break;

                    case BidiClass.BN:
                        levels[i] = Removed;
                        break;

                    case BidiClass.B:
                        // X8: a paragraph separator is at the paragraph level and ends every embedding and isolate.
                        embedding[i] = (byte)paragraphLevel;
                        levels[i] = (sbyte)paragraphLevel;
                        top = 0;
                        overflowIsolates = 0;
                        overflowEmbeddings = 0;
                        validIsolates = 0;
                        break;

                    default:
                        // X6.
                        Assign(i, stack[top]);
                        break;
                }
            }
        }

        // The level of a character that is not removed, and its type when an override applies.
        private void Assign(int index, StatusEntry entry)
        {
            embedding[index] = entry.Level;
            levels[index] = (sbyte)entry.Level;
            if (entry.Override != NoOverride)
            {
                characterTypes[index] = entry.Override == OverrideLeft ? BidiClass.L : BidiClass.R;
            }
        }

        // X9 and X10: the characters that are not removed make level runs (BD7), the level runs make isolating run sequences
        // (BD13), and every sequence is resolved by itself with the weak, neutral and implicit rules.
        private void ResolveRuns()
        {
            var runCount = 0;
            var previousLevel = -1;
            for (var i = 0; i < length; i++)
            {
                if (!IsRemoved(classes[i]) && embedding[i] != previousLevel)
                {
                    runCount++;
                    previousLevel = embedding[i];
                }
            }

            if (runCount == 0)
            {
                return;
            }

            // The first and the last character of each level run, in the order of the text.
            var runFirst = new int[runCount];
            var runLast = new int[runCount];
            runCount = 0;
            previousLevel = -1;
            var last = -1;
            for (var i = 0; i < length; i++)
            {
                if (IsRemoved(classes[i]))
                {
                    continue;
                }

                if (embedding[i] != previousLevel)
                {
                    if (runCount > 0)
                    {
                        runLast[runCount - 1] = last;
                    }

                    runFirst[runCount++] = i;
                    previousLevel = embedding[i];
                }

                last = i;
            }

            runLast[runCount - 1] = last;

            for (var run = 0; run < runCount; run++)
            {
                // A level run that starts with the PDI of an isolate initiator goes on the sequence of that initiator.
                var first = runFirst[run];
                if (classes[first] == BidiClass.PDI && match[first] >= 0)
                {
                    continue;
                }

                var count = 0;
                var current = run;
                while (true)
                {
                    for (var i = runFirst[current]; i <= runLast[current]; i++)
                    {
                        if (!IsRemoved(classes[i]))
                        {
                            sequence[count] = i;
                            sequenceTypes[count] = characterTypes[i];
                            count++;
                        }
                    }

                    // The sequence goes on with the level run that starts with the matching PDI of its last character, if that
                    // is an isolate initiator that has one (the PDI always starts a level run when the initiator ends one).
                    var lastCharacter = sequence[count - 1];
                    if (!IsIsolateInitiator(classes[lastCharacter]) || match[lastCharacter] < 0)
                    {
                        break;
                    }

                    var next = Array.BinarySearch(runFirst, 0, runCount, match[lastCharacter]);
                    if (next < 0)
                    {
                        break;
                    }

                    current = next;
                }

                ResolveSequence(count);
            }
        }

        // X10 for the sequence in sequence[0..count), then W1 to W7, N0 to N2, I1 and I2.
        private void ResolveSequence(int count)
        {
            var types = sequenceTypes.AsSpan(0, count);
            var level = (int)embedding[sequence[0]];

            // sos: the higher of the level of the sequence and that of the character before it, or the paragraph level.
            var before = paragraphLevel;
            for (var i = sequence[0] - 1; i >= 0; i--)
            {
                if (!IsRemoved(classes[i]))
                {
                    before = embedding[i];
                    break;
                }
            }

            // eos: the same with the character after the sequence; a sequence that ends with an isolate initiator (which has
            // no matching PDI, or it would go on) is compared with the paragraph level.
            var lastCharacter = sequence[count - 1];
            var after = paragraphLevel;
            if (!IsIsolateInitiator(classes[lastCharacter]))
            {
                for (var i = lastCharacter + 1; i < length; i++)
                {
                    if (!IsRemoved(classes[i]))
                    {
                        after = embedding[i];
                        break;
                    }
                }
            }

            var startOfSequence = (Math.Max(before, level) & 1) == 0 ? BidiClass.L : BidiClass.R;
            var endOfSequence = (Math.Max(after, level) & 1) == 0 ? BidiClass.L : BidiClass.R;
            var embeddingDirection = (level & 1) == 0 ? BidiClass.L : BidiClass.R;

            ResolveWeakTypes(types, startOfSequence);
            if (hasBrackets)
            {
                ResolvePairedBrackets(types, embeddingDirection, startOfSequence);
            }

            ResolveNeutralTypes(types, embeddingDirection, startOfSequence, endOfSequence);

            // I1 and I2: what is left is L, R, EN and AN.
            for (var i = 0; i < count; i++)
            {
                var type = types[i];
                var raise = (level & 1) == 0
                    ? type switch { BidiClass.R => 1, BidiClass.EN or BidiClass.AN => 2, _ => 0 }
                    : type switch { BidiClass.L or BidiClass.EN or BidiClass.AN => 1, _ => 0 };
                levels[sequence[i]] = (sbyte)(level + raise);
            }
        }

        // W1 to W7. startOfSequence is L or R.
        private static void ResolveWeakTypes(Span<BidiClass> types, BidiClass startOfSequence)
        {
            // W1: a nonspacing mark takes the type of the character before it, which is the start of the sequence if there is
            // none, and ON after an isolate initiator or a PDI.
            var previous = startOfSequence;
            for (var i = 0; i < types.Length; i++)
            {
                if (types[i] == BidiClass.NSM)
                {
                    types[i] = previous is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI ? BidiClass.ON : previous;
                }

                previous = types[i];
            }

            // W2: a European number after Arabic letters is an Arabic number. W3: AL becomes R (the letters are known by
            // the last strong type, which is kept apart from the array).
            var strong = startOfSequence;
            for (var i = 0; i < types.Length; i++)
            {
                switch (types[i])
                {
                    case BidiClass.L or BidiClass.R:
                        strong = types[i];
                        break;
                    case BidiClass.AL:
                        strong = BidiClass.AL;
                        types[i] = BidiClass.R;
                        break;
                    case BidiClass.EN when strong == BidiClass.AL:
                        types[i] = BidiClass.AN;
                        break;
                }
            }

            // W4: a single separator between two numbers of the same type. A European separator is for European numbers
            // only; a common separator is for either type.
            for (var i = 1; i < types.Length - 1; i++)
            {
                var type = types[i];
                if (type is not (BidiClass.ES or BidiClass.CS))
                {
                    continue;
                }

                var before = types[i - 1];
                var after = types[i + 1];
                if (before == BidiClass.EN && after == BidiClass.EN)
                {
                    types[i] = BidiClass.EN;
                }
                else if (type == BidiClass.CS && before == BidiClass.AN && after == BidiClass.AN)
                {
                    types[i] = BidiClass.AN;
                }
            }

            // W5: a sequence of European terminators next to a European number is European numbers.
            for (var i = 0; i < types.Length;)
            {
                if (types[i] != BidiClass.ET)
                {
                    i++;
                    continue;
                }

                var end = i + 1;
                while (end < types.Length && types[end] == BidiClass.ET)
                {
                    end++;
                }

                if ((i > 0 && types[i - 1] == BidiClass.EN) || (end < types.Length && types[end] == BidiClass.EN))
                {
                    types[i..end].Fill(BidiClass.EN);
                }

                i = end;
            }

            // W6: the separators and terminators that are left are neutral.
            for (var i = 0; i < types.Length; i++)
            {
                if (types[i] is BidiClass.ES or BidiClass.ET or BidiClass.CS)
                {
                    types[i] = BidiClass.ON;
                }
            }

            // W7: a European number after L (the start of the sequence counts) is L.
            strong = startOfSequence;
            for (var i = 0; i < types.Length; i++)
            {
                switch (types[i])
                {
                    case BidiClass.L or BidiClass.R:
                        strong = types[i];
                        break;
                    case BidiClass.EN when strong == BidiClass.L:
                        types[i] = BidiClass.L;
                        break;
                }
            }
        }

        // N0, with BD14 to BD16: the bracket pairs of the sequence, and the direction that each pair takes.
        private void ResolvePairedBrackets(Span<BidiClass> types, BidiClass embeddingDirection, BidiClass startOfSequence)
        {
            // BD16. The stack holds the identity and the position of the opening brackets that have not been closed. Only
            // a character that is still ON is a bracket (BD14, BD15): an override or a rule before this one may have
            // changed it. Once the stack is full BD16 stops for the rest of the sequence, and the pairs found so far stay.
            Span<int> openIds = stackalloc int[MaxBracketDepth];
            Span<int> openPositions = stackalloc int[MaxBracketDepth];
            var depth = 0;
            var pairs = 0;
            Span<int> ends = default;

            for (var i = 0; i < types.Length; i++)
            {
                if (types[i] != BidiClass.ON)
                {
                    continue;
                }

                var id = brackets[sequence[i]];
                if (id == 0)
                {
                    continue;
                }

                if (id > 0)
                {
                    if (depth == MaxBracketDepth)
                    {
                        break;
                    }

                    if (ends.IsEmpty)
                    {
                        pairEnds ??= new int[length];
                        ends = pairEnds.AsSpan(0, types.Length);
                        ends.Fill(-1);
                    }

                    openIds[depth] = id;
                    openPositions[depth] = i;
                    depth++;
                }
                else
                {
                    // A closing bracket pairs with the nearest opening bracket of its pair that is on the stack; the ones
                    // above it are never closed and are dropped.
                    for (var entry = depth - 1; entry >= 0; entry--)
                    {
                        if (openIds[entry] == -id)
                        {
                            ends[openPositions[entry]] = i;
                            pairs++;
                            depth = entry;
                            break;
                        }
                    }
                }
            }

            // The pairs in the order of their opening brackets, which is the order of the positions in ends.
            for (var open = 0; open < types.Length && pairs > 0; open++)
            {
                var close = ends[open];
                if (close >= 0)
                {
                    pairs--;
                    ResolvePair(types, open, close, embeddingDirection, startOfSequence);
                }
            }
        }

        // N0 a to d for one pair of brackets. The numbers EN and AN count as R here.
        private void ResolvePair(Span<BidiClass> types, int open, int close, BidiClass embeddingDirection, BidiClass startOfSequence)
        {
            var foundEmbeddingDirection = false;
            var foundOpposite = false;
            for (var i = open + 1; i < close; i++)
            {
                var strong = StrongDirection(types[i]);
                if (strong == embeddingDirection)
                {
                    foundEmbeddingDirection = true;
                    break;
                }

                if (strong != BidiClass.ON)
                {
                    foundOpposite = true;
                }
            }

            BidiClass resolved;
            if (foundEmbeddingDirection)
            {
                // b: a strong type that matches the embedding direction is inside.
                resolved = embeddingDirection;
            }
            else if (foundOpposite)
            {
                // c: only the opposite direction is inside. If the strong type before the pair (the start of the sequence if
                // there is none) is the opposite one too, the pair takes it (c.1), otherwise the embedding direction (c.2).
                var context = startOfSequence;
                for (var i = open - 1; i >= 0; i--)
                {
                    var strong = StrongDirection(types[i]);
                    if (strong != BidiClass.ON)
                    {
                        context = strong;
                        break;
                    }
                }

                resolved = context != embeddingDirection ? context : embeddingDirection;
            }
            else
            {
                // d: no strong type is inside; the brackets stay neutral.
                return;
            }

            types[open] = resolved;
            types[close] = resolved;

            // A nonspacing mark (by its original class, before W1 changed it) right after a bracket that became L or R takes
            // its type. The characters that rule X9 removed are not in the sequence, so they do not stand between. The rule
            // names both brackets and is applied to both; after the opening bracket N1 and N2 would give the mark the same
            // type anyway, so only the loop after the closing bracket is visible in the results.
            for (var i = open + 1; i < close && classes[sequence[i]] == BidiClass.NSM; i++)
            {
                types[i] = resolved;
            }

            for (var i = close + 1; i < types.Length && classes[sequence[i]] == BidiClass.NSM; i++)
            {
                types[i] = resolved;
            }
        }

        // The strong direction of a type for rule N0 (L or R; ON if there is none): EN and AN count as R.
        private static BidiClass StrongDirection(BidiClass type) => type switch
        {
            BidiClass.L => BidiClass.L,
            BidiClass.R or BidiClass.AL or BidiClass.EN or BidiClass.AN => BidiClass.R,
            _ => BidiClass.ON,
        };

        // N1 and N2: a run of neutrals between two characters of the same direction (EN and AN count as R; the start and
        // the end of the sequence count as characters of their direction) takes that direction; any other takes the
        // embedding direction.
        private static void ResolveNeutralTypes(Span<BidiClass> types, BidiClass embeddingDirection, BidiClass startOfSequence, BidiClass endOfSequence)
        {
            for (var i = 0; i < types.Length;)
            {
                if (!IsNeutral(types[i]))
                {
                    i++;
                    continue;
                }

                var end = i + 1;
                while (end < types.Length && IsNeutral(types[end]))
                {
                    end++;
                }

                var leading = i == 0 ? startOfSequence : StrongDirection(types[i - 1]);
                var trailing = end == types.Length ? endOfSequence : StrongDirection(types[end]);
                types[i..end].Fill(leading == trailing ? leading : embeddingDirection);
                i = end;
            }
        }

        // An entry of the directional status stack (X1).
        private struct StatusEntry
        {
            public byte Level;
            public byte Override;
            public bool Isolate;
        }
    }
}
