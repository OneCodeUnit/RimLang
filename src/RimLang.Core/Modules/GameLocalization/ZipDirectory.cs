using static System.Buffers.Binary.BinaryPrimitives;

namespace RimLang.Core.Modules.GameLocalization;

internal static class ZipDirectory
{
    // ZipArchive.Entries создаёт все объекты сразу. Сначала обходим заголовки
    // на том же потоке, без выделения памяти под имена и содержимое записей.
    private const int MaxEntries = 100_000;
    private const int MaxDirectoryBytes = 32 * 1024 * 1024;
    private const string Invalid = "Повреждён каталог ZIP-архива перевода.";
    private const string TooMany = "В архиве перевода слишком много записей.";

    public static void Validate(Stream stream, CancellationToken token)
    {
        const int endSize = 22;
        byte[] tail = new byte[Math.Min(stream.Length, endSize + ushort.MaxValue)];
        stream.Position = stream.Length - tail.Length;
        stream.ReadExactly(tail);
        if (tail.Length < endSize)
            throw new InvalidDataException(Invalid);

        int index = tail.AsSpan(0, tail.Length - endSize + 4).LastIndexOf("PK\x05\x06"u8);
        if (index < 0)
            throw new InvalidDataException(Invalid);
        ReadOnlySpan<byte> end = tail.AsSpan(index);
        if (end.Length != endSize + ReadUInt16LittleEndian(end[20..]) ||
            ReadUInt32LittleEndian(end[4..]) != 0 || ReadUInt16LittleEndian(end[8..]) != ReadUInt16LittleEndian(end[10..]))
            throw new InvalidDataException(Invalid);

        long limit = stream.Length - end.Length;
        long count = ReadUInt16LittleEndian(end[10..]);
        long size = ReadUInt32LittleEndian(end[12..]);
        long offset = ReadUInt32LittleEndian(end[16..]);
        Span<byte> header = stackalloc byte[56];
        if (count == ushort.MaxValue || size == uint.MaxValue || offset == uint.MaxValue)
        {
            // Локатор ZIP64 непосредственно предшествует обычной концевой записи.
            ReadAt(stream, limit - 20, header[..20]);
            if (header.StartsWith("PK\x06\x07"u8))
            {
                long position = ReadInt64LittleEndian(header[8..]);
                ReadAt(stream, position, header);
                if (!header.StartsWith("PK\x06\x06"u8) || position > limit - 76 ||
                    ReadInt64LittleEndian(header[4..]) != limit - position - 32 ||
                    ReadInt64LittleEndian(header[16..]) != 0)
                    throw new InvalidDataException(Invalid);

                long entries = ReadInt64LittleEndian(header[32..]);
                long bytes = ReadInt64LittleEndian(header[40..]);
                long start = ReadInt64LittleEndian(header[48..]);
                if (ReadInt64LittleEndian(header[24..]) != entries ||
                    (count != ushort.MaxValue && count != entries) ||
                    (size != uint.MaxValue && size != bytes) || (offset != uint.MaxValue && offset != start))
                    throw new InvalidDataException(Invalid);
                (limit, count, size, offset) = (position, entries, bytes, start);
            }
        }

        if (count > MaxEntries)
            throw new InvalidDataException(TooMany);
        if (size > MaxDirectoryBytes)
            throw new InvalidDataException("Каталог ZIP-архива превышает 32 МиБ.");
        if (count < 0 || size < 0 || offset < 0 || offset != limit - size)
            throw new InvalidDataException(Invalid);

        int actual = 0;
        while (offset < limit)
        {
            token.ThrowIfCancellationRequested();
            if (++actual > MaxEntries)
                throw new InvalidDataException(TooMany);
            ReadAt(stream, offset, header[..46]);
            if (!header.StartsWith("PK\x01\x02"u8))
                throw new InvalidDataException(Invalid);
            // Фиксированный заголовок, имя, дополнительные поля и комментарий.
            offset += 46 + ReadUInt16LittleEndian(header[28..]) +
                ReadUInt16LittleEndian(header[30..]) + ReadUInt16LittleEndian(header[32..]);
        }

        if (offset != limit || actual != count)
            throw new InvalidDataException(Invalid);
        stream.Position = 0;
    }

    private static void ReadAt(Stream stream, long offset, Span<byte> buffer)
    {
        if (offset < 0 || offset > stream.Length - buffer.Length)
            throw new InvalidDataException(Invalid);
        stream.Position = offset;
        stream.ReadExactly(buffer);
    }
}
