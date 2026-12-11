using System.Text;

namespace StageTourEnhanced.Charts
{
    /// Chart and song.ini text should be UTF-8, but older charts are often saved as Latin-1 (accented lyrics,
    /// artist names). Encoding.UTF8 never throws on bad bytes, it turns them into '�', so decode strictly
    /// and fall back to Latin-1 when the bytes aren't valid UTF-8.
    public static class TextDecoding
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// A whole text file: UTF-16 with a byte order mark, else UTF-8 (BOM optional), else Latin-1.
        public static string Decode(byte[] bytes)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return Decode(bytes, start, bytes.Length - start);
        }

        /// A piece of text with no byte order mark (a MIDI text event): UTF-8, else Latin-1.
        public static string Decode(byte[] bytes, int index, int count)
        {
            try { return StrictUtf8.GetString(bytes, index, count); }
            catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes, index, count); }
        }
    }
}
