using Toykhan.Hattat.Interop;

namespace Toykhan.Hattat.Fonts;

/// <summary>Produces small fonts for embedding.</summary>
internal static class FontSubsetter
{
    /// <summary>
    /// Returns a single-face font that contains the given glyphs and glyph 0 (with its outline), with glyph ids unchanged,
    /// so glyph runs shaped against the original face can be drawn with the subset.
    /// Glyph ids the face does not have are ignored.
    /// </summary>
    /// <exception cref="HattatFontException">The native subsetter failed.</exception>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    public static unsafe byte[] Subset(FontFace face, IReadOnlyCollection<ushort> glyphIds)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(glyphIds);

        // The lease keeps the native face alive until this call returns, even if the face is disposed meanwhile.
        using var lease = face.Acquire();
        var source = lease.HbFace.Handle;
        var glyphCount = face.GlyphCount;

        var input = IntPtr.Zero;
        var subsetFace = IntPtr.Zero;
        var blob = IntPtr.Zero;
        try
        {
            input = HbSubsetNative.hb_subset_input_create_or_fail();
            if (input == IntPtr.Zero)
            {
                throw new HattatFontException("The font subsetter could not be started.");
            }

            HbSubsetNative.hb_subset_input_set_flags(input, HbSubsetNative.RetainGids | HbSubsetNative.NotdefOutline);
            var glyphSet = HbSubsetNative.hb_subset_input_glyph_set(input);
            HbSubsetNative.hb_set_add(glyphSet, 0);
            foreach (var id in glyphIds)
            {
                if (id < glyphCount)
                {
                    HbSubsetNative.hb_set_add(glyphSet, id);
                }
            }

            subsetFace = HbSubsetNative.hb_subset_or_fail(source, input);
            if (subsetFace == IntPtr.Zero)
            {
                throw new HattatFontException("The font could not be subset.");
            }

            blob = HbSubsetNative.hb_face_reference_blob(subsetFace);
            uint length = 0;
            var data = blob == IntPtr.Zero ? null : HbSubsetNative.hb_blob_get_data(blob, &length);
            if (data == null || length == 0)
            {
                throw new HattatFontException("The font subsetter produced no data.");
            }

            return new ReadOnlySpan<byte>(data, checked((int)length)).ToArray();
        }
        finally
        {
            if (blob != IntPtr.Zero)
            {
                HbSubsetNative.hb_blob_destroy(blob);
            }

            if (subsetFace != IntPtr.Zero)
            {
                HbSubsetNative.hb_face_destroy(subsetFace);
            }

            if (input != IntPtr.Zero)
            {
                HbSubsetNative.hb_subset_input_destroy(input);
            }
        }
    }
}
