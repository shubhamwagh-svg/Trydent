using System.Buffers.Binary;
using CFS.Gate.Application.Common.Exceptions;

namespace CFS.Gate.Infrastructure.Storage;

public readonly record struct ImageMetadata(
    string ContentType,
    string Extension,
    int Width,
    int Height);

/// <summary>
/// Fast, zero-allocation binary image header parser for JPEG, PNG, and WebP formats.
/// Extracts dimensions and format metadata directly from headers without raster decoding.
/// </summary>
public static class ImageHeaderParser
{
    public static ImageMetadata Parse(ReadOnlySpan<byte> bytes)
    {
        if (TryParsePng(bytes, out var pngMeta))
            return pngMeta;

        if (TryParseJpeg(bytes, out var jpegMeta))
            return jpegMeta;

        if (TryParseWebP(bytes, out var webpMeta))
            return webpMeta;

        throw new InvalidImageException("Unsupported or invalid image format.");
    }

    private static bool TryParsePng(ReadOnlySpan<byte> bytes, out ImageMetadata metadata)
    {
        metadata = default;

        // PNG signature (8 bytes) + IHDR chunk header (8 bytes) + width & height (8 bytes) = 24 bytes minimum
        if (bytes.Length < 24)
            return false;

        // Magic bytes: 0x89, 'P', 'N', 'G', '\r', '\n', 0x1A, '\n'
        if (bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47 ||
            bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
        {
            return false;
        }

        // The very first chunk in a valid PNG is always IHDR at offset 12: 'I', 'H', 'D', 'R'
        if (bytes[12] != 0x49 || bytes[13] != 0x48 || bytes[14] != 0x44 || bytes[15] != 0x52)
            return false;

        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.Slice(20, 4));

        if (width <= 0 || height <= 0)
            return false;

        metadata = new ImageMetadata("image/png", ".png", width, height);
        return true;
    }

    private static bool TryParseJpeg(ReadOnlySpan<byte> bytes, out ImageMetadata metadata)
    {
        metadata = default;

        // Minimum valid JPEG is SOI (2) + SOF (8+) + EOI (2) = at least 12 bytes
        if (bytes.Length < 12)
            return false;

        // SOI marker: 0xFF, 0xD8
        if (bytes[0] != 0xFF || bytes[1] != 0xD8)
            return false;

        var offset = 2;
        while (offset < bytes.Length)
        {
            if (bytes[offset] != 0xFF)
                return false;

            // Skip consecutive 0xFF padding bytes
            while (offset < bytes.Length && bytes[offset] == 0xFF)
                offset++;

            if (offset >= bytes.Length)
                return false;

            var marker = bytes[offset++];

            // Standalone markers with no payload
            if (marker is 0xD8 // SOI
                or 0x01        // TEM
                or >= 0xD0 and <= 0xD7) // RST0..RST7
            {
                continue;
            }

            // End of Image or Start of Scan (entropy-coded scan data begins without SOF preceding it)
            if (marker is 0xD9 or 0xDA)
                return false;

            // Marker must contain 2-byte big-endian payload length
            if (offset + 2 > bytes.Length)
                return false;

            var length = (int)BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset, 2));
            if (length < 2 || offset + length > bytes.Length)
                return false;

            // Check for Start Of Frame (SOF) markers
            if (IsSofMarker(marker))
            {
                // SOF segment contains: length (2) + precision (1) + height (2) + width (2) + components (1) => minimum 8 bytes
                if (length < 8)
                    return false;

                var height = (int)BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 3, 2));
                var width = (int)BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset + 5, 2));

                if (width <= 0 || height <= 0)
                    return false;

                metadata = new ImageMetadata("image/jpeg", ".jpg", width, height);
                return true;
            }

            // Skip marker payload (length includes the 2 length bytes themselves)
            offset += length;
        }

        return false;
    }

    private static bool IsSofMarker(byte marker) =>
        marker is 0xC0 // SOF0: Baseline DCT
            or 0xC1     // SOF1: Extended sequential DCT
            or 0xC2     // SOF2: Progressive DCT
            or 0xC3     // SOF3: Lossless
            or 0xC5     // SOF5: Differential sequential DCT
            or 0xC6     // SOF6: Differential progressive DCT
            or 0xC7     // SOF7: Differential lossless
            or 0xC9     // SOF9: Extended sequential DCT, arithmetic
            or 0xCA     // SOF10: Progressive DCT, arithmetic
            or 0xCB     // SOF11: Lossless, arithmetic
            or 0xCD     // SOF13: Differential sequential DCT, arithmetic
            or 0xCE     // SOF14: Differential progressive DCT, arithmetic
            or 0xCF;    // SOF15: Differential lossless, arithmetic

    private static bool TryParseWebP(ReadOnlySpan<byte> bytes, out ImageMetadata metadata)
    {
        metadata = default;

        // RIFF header: "RIFF" (4) + file size (4) + "WEBP" (4) + FourCC (4) = 16 bytes minimum
        if (bytes.Length < 16)
            return false;

        // Magic bytes: "RIFF"
        if (bytes[0] != 0x52 || bytes[1] != 0x49 || bytes[2] != 0x46 || bytes[3] != 0x46)
            return false;

        // Form type: "WEBP"
        if (bytes[8] != 0x57 || bytes[9] != 0x45 || bytes[10] != 0x42 || bytes[11] != 0x50)
            return false;

        var c0 = bytes[12];
        var c1 = bytes[13];
        var c2 = bytes[14];
        var c3 = bytes[15];

        // 1. "VP8 " - Lossy WebP
        if (c0 == 0x56 && c1 == 0x50 && c2 == 0x38 && c3 == 0x20)
        {
            if (bytes.Length < 30)
                return false;

            // Start code: 0x9D, 0x01, 0x2A at bytes 23..25
            if (bytes[23] != 0x9D || bytes[24] != 0x01 || bytes[25] != 0x2A)
                return false;

            var width = (bytes[26] | (bytes[27] << 8)) & 0x3FFF;
            var height = (bytes[28] | (bytes[29] << 8)) & 0x3FFF;

            if (width <= 0 || height <= 0)
                return false;

            metadata = new ImageMetadata("image/webp", ".webp", width, height);
            return true;
        }

        // 2. "VP8L" - Lossless WebP
        if (c0 == 0x56 && c1 == 0x50 && c2 == 0x38 && c3 == 0x4C)
        {
            if (bytes.Length < 25)
                return false;

            // Signature byte 0x2F at offset 20
            if (bytes[20] != 0x2F)
                return false;

            var val = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(21, 4));
            var width = (int)(val & 0x3FFF) + 1;
            var height = (int)((val >> 14) & 0x3FFF) + 1;

            if (width <= 0 || height <= 0)
                return false;

            metadata = new ImageMetadata("image/webp", ".webp", width, height);
            return true;
        }

        // 3. "VP8X" - Extended WebP
        if (c0 == 0x56 && c1 == 0x50 && c2 == 0x38 && c3 == 0x58)
        {
            if (bytes.Length < 30)
                return false;

            var width = 1 + (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16));
            var height = 1 + (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16));

            if (width <= 0 || height <= 0)
                return false;

            metadata = new ImageMetadata("image/webp", ".webp", width, height);
            return true;
        }

        return false;
    }
}
