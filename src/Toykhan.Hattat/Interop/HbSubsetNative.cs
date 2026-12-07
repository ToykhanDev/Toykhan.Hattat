using System.Runtime.InteropServices;

namespace Toykhan.Hattat.Interop;

/// <summary>
/// The HarfBuzz subsetting functions. They are part of the native library that HarfBuzzSharp ships,
/// but the managed wrapper does not surface them. This is the only place that calls them; a test
/// verifies on every supported system that each symbol is exported.
/// </summary>
internal static unsafe class HbSubsetNative
{
    private const string Library = "libHarfBuzzSharp";

    /// <summary>HB_SUBSET_FLAGS_RETAIN_GIDS: glyphs keep their ids; dropped glyphs become empty.</summary>
    public const uint RetainGids = 0x2;

    /// <summary>HB_SUBSET_FLAGS_NOTDEF_OUTLINE: glyph 0 keeps its outline, so a missing character stays visible.</summary>
    public const uint NotdefOutline = 0x40;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr hb_subset_input_create_or_fail();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hb_subset_input_destroy(IntPtr input);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr hb_subset_input_glyph_set(IntPtr input);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hb_subset_input_set_flags(IntPtr input, uint flags);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hb_set_add(IntPtr set, uint codepoint);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr hb_subset_or_fail(IntPtr sourceFace, IntPtr input);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr hb_face_reference_blob(IntPtr face);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hb_face_destroy(IntPtr face);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern byte* hb_blob_get_data(IntPtr blob, uint* length);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hb_blob_destroy(IntPtr blob);
}
