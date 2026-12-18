namespace Toykhan.Hattat.Text.LineBreaking;

/// <summary>Whether a line may be, or must be, broken at a position of a text (UAX #14).</summary>
internal enum BreakOpportunity : byte
{
    /// <summary>The line must not be broken here.</summary>
    Prohibited,

    /// <summary>A break opportunity: the line may be broken here, and need not be.</summary>
    Allowed,

    /// <summary>The line must be broken here: after a hard line break character, and at the end of the text.</summary>
    Mandatory,
}
