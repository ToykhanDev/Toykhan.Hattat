namespace Toykhan.Hattat.Reports;

/// <summary>A section that is on a page: the block of the flow, how it is laid out, and where it stands.</summary>
/// <param name="Block">The block of the flow. A header that is printed again on a page is the block of the header that was printed first.</param>
/// <param name="Layout">The section as it is printed. A header that is printed again has the layout of the first, the same object.</param>
/// <param name="Top">The top of the section, in units from the top of the content area of the page.</param>
/// <param name="Repeated">Whether the section is a header that is printed again, on a page that its group goes on to.</param>
internal sealed record PlacedSection(FlowBlock Block, LaidOutSection Layout, long Top, bool Repeated);

/// <summary>A page of the report, without the page header and the page footer, which are laid out when the number of the pages is known.</summary>
/// <param name="ReportHeader">The report header, on the first page; null on the others and when the report has none. It stands at the top of the
/// content area.</param>
/// <param name="PageHeaderTop">Where the page header stands, in units from the top of the content area: after the report header on the first page, so
/// the height of the report header (0 when it has none), and at the top on every other page. The page footer stands at the bottom of the content
/// area.</param>
/// <param name="Body">The sections of the body, from the top to the bottom: the headers that are printed again first, and then the others, in the
/// order of the flow. The first stands under the page header. The list is empty only for the first page when the report header is all that the
/// page has, and for the page of a report that has no section to print in its body.</param>
/// <param name="HeaderRow">The row of the values of the first section of the page, the report header included and the headers that are printed again
/// left out; the row that the page header is asked for. For a page that has no section, the row of the report header, or else 0 if the report has
/// rows and -1 if it has none.</param>
/// <param name="FooterRow">The row of the values of the last section of the page (the headers that are printed again are never the last); the row
/// that the page footer is asked for. For a page that has no section, as <paramref name="HeaderRow"/>.</param>
internal sealed record ReportPage(PlacedSection? ReportHeader, long PageHeaderTop, IReadOnlyList<PlacedSection> Body, int HeaderRow, int FooterRow);

/// <summary>
/// Divides the sections of a flow into pages: which sections go together on a page, where a page ends, which headers are printed again on the
/// next page, and what is told when a section does not fit. It works on the heights of the layouts and does nothing else with
/// the values of the report: the sections are laid out once, and a header that is printed again is the same layout.
/// </summary>
/// <remarks>
/// <para>
/// <b>The body.</b> A page has the report header (on the first page) and the sections of the body in its content area, between the page header and
/// the page footer: the body is the content area less both, and the report header takes room from it on the first page. A section fits if it passes
/// the room that is left by at most 0.1 mm (<see cref="ReportUnits.Fits"/>); the heights are added as they are, without a rounding of their own.
/// </para>
/// <para>
/// <b>Chains.</b> The sections that are kept together are a chain. A chain is, in this order and each part possibly empty: headers of groups whose
/// level grows (each group inside the one before), one detail, and footers that go outward (the level of a group footer falls, and the report
/// footer is the outermost). A section that breaks the order starts a new chain: a header of the same level or of a group outside the one before,
/// a header after a detail or a footer, a second detail, a detail after a footer, a footer of the same level or of a group inside the footer
/// before it. So when the detail is not printed, the headers of groups that follow each other are not one chain, but a header is kept with the
/// footer that follows it, and a footer with the footers outside it and the report footer. A report whose detail is printed has the chains that
/// the headers, the first detail and the footers after it make. A section that starts a page cuts a chain before it and starts the next.
/// </para>
/// <para>
/// For each chain, in turn: (1) if its first section starts a page and the page is not empty, a new page is opened; (2) if the chain fits what is
/// left of the page it is put there; (3) otherwise, if the page is not empty and the chain fits a new page together with the headers that are
/// printed again on it (those that the page leaves out for the first section of the chain are not on it), a new page is opened and the chain is
/// put there; (4) otherwise the sections are put one by one, and each that does not fit goes on a new page if the page is not empty; (5) a
/// section that does not fit an empty page is put there all the same, with a <see cref="ReportWarningKind.SectionTooTall"/>. A page that has
/// only the headers that are printed again, or nothing, is empty, and the report header makes the first page not empty. An empty page is never
/// left for a new one, so the pages are at most as many as the sections, and the work ends for any input.
/// </para>
/// <para>
/// <b>Headers that are printed again.</b> A page that is opened for a section has, at its top, the headers of the groups that the section is in, from
/// the outermost, that were printed on an earlier page and are to be printed again (<see cref="ReportSection.RepeatOnEveryPage"/>): all the groups
/// for a detail, those of the levels above for a header, those of its level and above for a footer, none for the report footer
/// (<see cref="FlowBlock.Inside"/>). The headers that do not leave room for the section are left out, from the outermost on, and each is told
/// (<see cref="ReportWarningKind.RepeatedHeaderDropped"/>). A header that comes later in the chain that is being put is not printed again on the page
/// that it is not on.
/// </para>
/// <para>
/// <b>Warnings.</b> They are told with the path of the section of the template (<see cref="ReportPaths.Section"/>) and no name. The layout of each
/// block is asked for before any page is made, in the order of the flow, so what the layout tells comes first.
/// </para>
/// <para>
/// <b>Time.</b> Each block is looked at a constant number of times (the levels of its groups are at most three), so the time is linear in the number
/// of blocks. The token is looked at before each layout and before each chain.
/// </para>
/// </remarks>
internal static class Paginator
{
    /// <summary>Divides a flow into pages.</summary>
    /// <param name="flow">The flow: the sections that are printed, in order, as the data side found them.</param>
    /// <param name="layOut">Lays a block out; called once for each block of the flow, the report header first, and in the order of the flow.</param>
    /// <param name="contentHeight">The height of the content area of a page, in units.</param>
    /// <param name="pageHeaderHeight">The height that the page header takes on a page, in units; 0 when it is not printed. It is the same on every
    /// page.</param>
    /// <param name="pageFooterHeight">The height that the page footer takes on a page, in units; 0 when it is not printed.</param>
    /// <param name="warnings">The collector that a section that is too tall and a header that is left out are told to.</param>
    /// <param name="token">The token that cancels the work.</param>
    /// <returns>The pages: at least one. The first has the report header, if the report has one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="flow"/>, <paramref name="layOut"/> or <paramref name="warnings"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A height is below 0.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="layOut"/> gave no layout for a block.</exception>
    /// <exception cref="OperationCanceledException">The token is cancelled.</exception>
    internal static IReadOnlyList<ReportPage> Paginate(
        ReportFlow flow,
        Func<FlowBlock, LaidOutSection> layOut,
        long contentHeight,
        long pageHeaderHeight,
        long pageFooterHeight,
        WarningCollector warnings,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(layOut);
        ArgumentNullException.ThrowIfNull(warnings);
        ArgumentOutOfRangeException.ThrowIfNegative(contentHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(pageHeaderHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(pageFooterHeight);
        token.ThrowIfCancellationRequested();

        // A page header and a page footer that are not shorter than the content area together leave no room (the check of the template does not let
        // that through); every section is then too tall.
        var body = Math.Max(0, contentHeight - pageHeaderHeight - pageFooterHeight);
        return new Division(flow, layOut, body, pageHeaderHeight, warnings, token).Run();
    }

    // One division of a flow: what a page holds so far, the headers that are on a page and may be printed again, and the pages that are done.
    private sealed class Division
    {
        private readonly ReportFlow _flow;
        private readonly Func<FlowBlock, LaidOutSection> _layOut;
        private readonly long _body;
        private readonly long _pageHeaderHeight;
        private readonly WarningCollector _warnings;
        private readonly CancellationToken _token;

        // The layouts of the blocks of the body, in the order of the flow.
        private LaidOutSection[] _layouts = [];

        // The headers that are to be printed again and have been printed, by block: where each was printed first (the layout that the others share).
        private readonly Dictionary<FlowBlock, PlacedSection> _printed = [];
        private readonly List<ReportPage> _done = [];
        private readonly List<PlacedSection> _repeats = [];
        private Page _page = new();

        internal Division(
            ReportFlow flow,
            Func<FlowBlock, LaidOutSection> layOut,
            long body,
            long pageHeaderHeight,
            WarningCollector warnings,
            CancellationToken token)
        {
            _flow = flow;
            _layOut = layOut;
            _body = body;
            _pageHeaderHeight = pageHeaderHeight;
            _warnings = warnings;
            _token = token;
        }

        // The page that is being made. Used is what the report header, the headers that are printed again and the sections have taken of the body.
        private sealed class Page
        {
            internal PlacedSection? ReportHeader { get; set; }

            internal long Used { get; set; }

            // Whether a section that is not a header printed again, or the report header, is on the page: the page is empty if not.
            internal bool HasBody { get; set; }

            internal List<PlacedSection> Sections { get; } = [];
        }

        internal IReadOnlyList<ReportPage> Run()
        {
            var blocks = _flow.Body;
            var count = blocks.Count;
            var reportHeader = _flow.ReportHeader;
            var reportHeaderLayout = reportHeader is null ? null : Ask(reportHeader);
            _layouts = new LaidOutSection[count];
            for (var i = 0; i < count; i++)
            {
                _layouts[i] = Ask(blocks[i]);
            }

            _token.ThrowIfCancellationRequested();
            if (reportHeader is not null && reportHeaderLayout is not null)
            {
                // The report header stands above the page header and takes room from the body of the first page: a header that is higher than the
                // body is printed all the same (the first page is then full).
                if (!ReportUnits.Fits(reportHeaderLayout.Height, _body))
                {
                    TellTooTall(reportHeader);
                }

                _page.ReportHeader = new PlacedSection(reportHeader, reportHeaderLayout, 0, false);
                _page.Used = reportHeaderLayout.Height;
                _page.HasBody = true;
            }

            var start = 0;
            while (start < count)
            {
                _token.ThrowIfCancellationRequested();
                var end = ChainEnd(start);
                PlaceChain(start, end);
                start = end;
            }

            Close();
            return _done.ToArray();
        }

        private LaidOutSection Ask(FlowBlock block)
        {
            _token.ThrowIfCancellationRequested();
            return _layOut(block) ?? throw new InvalidOperationException("The layout of a block is null.");
        }

        // The end of the chain that starts at a block. A chain is, in this order and each part possibly empty: headers of groups whose level grows,
        // one detail, and footers that go outward (the level of a group footer falls, and the report footer is the outermost). A section that breaks
        // the order is the start of the next chain, and so is a section that starts a page.
        private int ChainEnd(int start)
        {
            var blocks = _flow.Body;
            var count = blocks.Count;
            var end = start + 1;
            var part = PartOf(blocks[start]);
            var level = LevelOf(blocks[start]);
            while (end < count && !StartsPage(blocks[end]))
            {
                var nextPart = PartOf(blocks[end]);
                var nextLevel = LevelOf(blocks[end]);
                var goesOn = nextPart > part
                    || (nextPart == part && ((part == ChainPart.Headers && nextLevel > level) || (part == ChainPart.Footers && nextLevel < level)));
                if (!goesOn)
                {
                    break;
                }

                part = nextPart;
                level = nextLevel;
                end++;
            }

            return end;
        }

        // The parts of a chain, in order.
        private enum ChainPart
        {
            Headers,
            Detail,
            Footers,
        }

        private static ChainPart PartOf(FlowBlock block) => block.Section.Kind switch
        {
            ReportSectionKind.GroupHeader => ChainPart.Headers,
            ReportSectionKind.Detail => ChainPart.Detail,
            _ => ChainPart.Footers,
        };

        // The level that orders the headers and the footers of a chain: the report footer, which is outside every group, has the level 0.
        private static int LevelOf(FlowBlock block) => block.Section.Kind == ReportSectionKind.ReportFooter ? 0 : block.Section.GroupLevel;

        // Only a header and a detail start a page: the flag is void on the other sections (the check of the template does not let it through).
        private static bool StartsPage(FlowBlock block) =>
            block.Section.StartOnNewPage && block.Section.Kind is ReportSectionKind.GroupHeader or ReportSectionKind.Detail;

        // Places a chain of the flow: a section that starts a page leaves a page that has something on it; a chain that does not fit what is left
        // of the page goes whole to a new page if it fits there with the headers that are printed again; and in every other case, the chain
        // fitting what is left of the page included, the sections are placed one by one.
        private void PlaceChain(int start, int end)
        {
            var first = _flow.Body[start];
            long total = 0;
            for (var i = start; i < end; i++)
            {
                total += _layouts[i].Height;
            }

            if (StartsPage(first) && _page.HasBody)
            {
                OpenPage(start);
            }

            if (!ReportUnits.Fits(_page.Used + total, _body) && _page.HasBody && ReportUnits.Fits(HeightOfRepeats(start) + total, _body))
            {
                OpenPage(start);
            }

            PlaceAll(start, end);
        }

        // Puts the sections of a chain on the page one by one: each that does not fit goes on a new page if the page is not empty, and is told if it
        // does not fit a page that is empty either.
        private void PlaceAll(int start, int end)
        {
            for (var i = start; i < end; i++)
            {
                var block = _flow.Body[i];
                var layout = _layouts[i];
                if (!ReportUnits.Fits(_page.Used + layout.Height, _body))
                {
                    if (_page.HasBody)
                    {
                        OpenPage(i);
                    }

                    if (!ReportUnits.Fits(_page.Used + layout.Height, _body))
                    {
                        TellTooTall(block);
                    }
                }

                var placed = Put(block, layout, repeated: false);
                if (block.Section.Kind == ReportSectionKind.GroupHeader && block.Section.RepeatOnEveryPage)
                {
                    _printed[block] = placed;
                }
            }
        }

        private PlacedSection Put(FlowBlock block, LaidOutSection layout, bool repeated)
        {
            var placed = new PlacedSection(block, layout, _pageHeaderHeight + _page.Used, repeated);
            _page.Sections.Add(placed);
            _page.Used += layout.Height;
            if (!repeated)
            {
                _page.HasBody = true;
            }

            return placed;
        }

        // The headers that are printed again for a section: those of the groups that it is in, from the outermost, that have been printed and are to
        // be printed again. The list is reused by the next call.
        private List<PlacedSection> RepeatsFor(FlowBlock block)
        {
            _repeats.Clear();
            foreach (var group in block.Inside)
            {
                if (group.Header is { } header && _printed.TryGetValue(header, out var placed))
                {
                    _repeats.Add(placed);
                }
            }

            return _repeats;
        }

        // The height of the headers that are printed again on a page that is opened for the section at a place of the flow: those that stay, and
        // not those that the page leaves out for it (the rule is that of the page that is opened, in one place).
        private long HeightOfRepeats(int place)
        {
            LeftOut(RepeatsFor(_flow.Body[place]), place, out var kept);
            return kept;
        }

        // Ends the page and opens the next, for the section at a place of the flow: the headers that are printed again come first, and the
        // outermost are left out, and told, as long as they and the section do not fit together.
        private void OpenPage(int place)
        {
            var repeats = RepeatsFor(_flow.Body[place]);
            var skip = LeftOut(repeats, place, out _);
            for (var i = 0; i < skip; i++)
            {
                _warnings.Add(ReportWarningKind.RepeatedHeaderDropped, ReportPaths.Section(repeats[i].Block.SectionIndex), null);
            }

            Close();
            _page = new Page();
            for (var i = skip; i < repeats.Count; i++)
            {
                var again = repeats[i];
                Put(again.Block, again.Layout, repeated: true);
            }
        }

        // How many of the headers that are printed again, from the outermost, a new page leaves out for the section at a place of the flow, so
        // that the others and the section fit together; and the height of the others.
        private int LeftOut(List<PlacedSection> repeats, int place, out long kept)
        {
            kept = 0;
            foreach (var placed in repeats)
            {
                kept += placed.Layout.Height;
            }

            var skip = 0;
            while (skip < repeats.Count && !ReportUnits.Fits(kept + _layouts[place].Height, _body))
            {
                kept -= repeats[skip].Layout.Height;
                skip++;
            }

            return skip;
        }

        private void TellTooTall(FlowBlock block) =>
            _warnings.Add(ReportWarningKind.SectionTooTall, ReportPaths.Section(block.SectionIndex), null);

        // Gives the page that is being made to the list of the pages.
        private void Close()
        {
            var sections = _page.Sections;
            var rowOfNone = _flow.RowCount > 0 ? 0 : -1;
            PlacedSection? firstOwn = null;
            PlacedSection? lastOwn = null;
            foreach (var placed in sections)
            {
                if (!placed.Repeated)
                {
                    firstOwn ??= placed;
                    lastOwn = placed;
                }
            }

            var reportHeader = _page.ReportHeader;
            var headerRow = (reportHeader ?? firstOwn)?.Block.ValueRow ?? rowOfNone;
            var footerRow = (lastOwn ?? reportHeader)?.Block.ValueRow ?? rowOfNone;
            var pageHeaderTop = reportHeader?.Layout.Height ?? 0;
            _done.Add(new ReportPage(reportHeader, pageHeaderTop, sections.ToArray(), headerRow, footerRow));
        }
    }
}
