using System.Runtime.InteropServices;
using SkiaSharp;

namespace Toykhan.Hattat.Tests.Gate;

/// <summary>
/// First gate, criterion 3: the native libraries load on this system and the HarfBuzz
/// build exposes the subsetting functions that the managed wrapper does not surface.
/// </summary>
public class NativeLibrariesTests
{
    [Fact]
    public void Skia_loads_and_reports_a_version()
    {
        using var paint = new SKPaint();
        Assert.False(string.IsNullOrEmpty(SkiaSharpVersion.Native.ToString()));
    }

    [Fact]
    public void HarfBuzz_loads_and_shapes_nothing_without_error()
    {
        using var buffer = new HarfBuzzSharp.Buffer();
        Assert.Equal(0, buffer.Length);
    }

    [Theory]
    [InlineData("hb_subset_input_create_or_fail")]
    [InlineData("hb_subset_input_destroy")]
    [InlineData("hb_subset_input_glyph_set")]
    [InlineData("hb_subset_input_set_flags")]
    [InlineData("hb_subset_or_fail")]
    [InlineData("hb_set_add")]
    [InlineData("hb_face_reference_blob")]
    [InlineData("hb_face_destroy")]
    [InlineData("hb_blob_get_data")]
    [InlineData("hb_blob_destroy")]
    public void HarfBuzz_native_library_exports_subset_function(string symbol)
    {
        Assert.True(
            NativeLibrary.TryLoad("libHarfBuzzSharp", typeof(HarfBuzzSharp.Buffer).Assembly, null, out var handle),
            $"libHarfBuzzSharp could not be loaded on {RuntimeInformation.RuntimeIdentifier}");
        Assert.True(
            NativeLibrary.TryGetExport(handle, symbol, out _),
            $"{symbol} is not exported by libHarfBuzzSharp on {RuntimeInformation.RuntimeIdentifier}");
    }
}
