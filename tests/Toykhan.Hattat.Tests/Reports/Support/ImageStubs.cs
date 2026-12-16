using System.Runtime.CompilerServices;

namespace Toykhan.Hattat.Tests.Reports.Support;

/// <summary>
/// <see cref="DocumentImage"/> objects for the tests that only pass an image on and compare which one it is. An image cannot be read from a file
/// here: the class has no public constructor, and the tests of the reports are not about the formats. The objects are made without their constructor,
/// so nothing of the image (its size, its bytes) is to be read from them.
/// </summary>
internal static class ImageStubs
{
    /// <summary>A new object, which is not any other.</summary>
    internal static DocumentImage New() => (DocumentImage)RuntimeHelpers.GetUninitializedObject(typeof(DocumentImage));
}
