using System.Buffers.Binary;
using System.Text;

namespace Netfds.Infrastructure.Apk;

public sealed class AxmlDocument
{
    public required string[] Strings { get; init; }
    public required AxmlElement Root { get; init; }
    public required IReadOnlyDictionary<int, int> ResourceIds { get; init; }
}

public sealed class AxmlElement
{
    public required string Name { get; init; }
    public required string Namespace { get; init; }
    public List<AxmlAttribute> Attributes { get; } = [];
    public List<AxmlElement> Children { get; } = [];
    public AxmlElement? Parent { get; set; }

    public AxmlAttribute? FindAttribute(string name)
    {
        return Attributes.FirstOrDefault(a =>
            a.Name.Equals(name, StringComparison.Ordinal) &&
            (string.IsNullOrEmpty(a.Namespace) || a.Namespace.Contains("android", StringComparison.OrdinalIgnoreCase)));
    }
}

public sealed class AxmlAttribute
{
    public required string Namespace { get; init; }
    public required string Name { get; init; }
    public string? RawValue { get; init; }
    public int Type { get; init; }
    public uint Data { get; init; }
    public string? StringValue { get; init; }
    public int? ResourceId { get; init; }

    public string? AsString()
    {
        if (!string.IsNullOrEmpty(StringValue))
        {
            return StringValue;
        }

        return Type switch
        {
            0x10 or 0x11 => Data.ToString(),
            0x12 => Data != 0 ? "true" : "false",
            _ => null,
        };
    }

    public int? AsInt32()
    {
        if (Type is 0x10 or 0x11)
        {
            return unchecked((int)Data);
        }

        return int.TryParse(AsString(), out var value) ? value : null;
    }
}

public static class AxmlParser
{
    private const ushort XmlType = 0x0003;
    private const ushort StringPoolType = 0x0001;
    private const ushort ResourceMapType = 0x0180;
    private const ushort StartElementType = 0x0102;
    private const ushort EndElementType = 0x0103;

    public static AxmlDocument Parse(byte[] data)
    {
        if (data.Length < 8)
        {
            throw new InvalidDataException("Android binary XML is too short.");
        }

        var type = BinaryPrimitives.ReadUInt16LittleEndian(data);
        if (type != XmlType)
        {
            throw new InvalidDataException($"Unexpected Android XML chunk type 0x{type:X4}.");
        }

        var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2));
        var totalSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        var end = Math.Min(data.Length, checked((int)totalSize));
        var offset = Math.Max((int)headerSize, 8);

        var strings = Array.Empty<string>();
        var resourceIds = new Dictionary<int, int>();
        var stack = new Stack<AxmlElement>();
        AxmlElement? root = null;

        while (offset + 8 <= end)
        {
            var chunkType = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
            var chunkHeaderSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 2));
            var chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
            if (chunkSize < 8 || offset + chunkSize > end)
            {
                break;
            }

            switch (chunkType)
            {
                case StringPoolType:
                    strings = ParseStringPool(data, offset);
                    break;
                case ResourceMapType:
                    resourceIds = ParseResourceMap(data, offset, chunkHeaderSize, (int)chunkSize);
                    break;
                case StartElementType:
                    {
                        var element = ParseStartElement(data, offset, chunkHeaderSize, strings, resourceIds);
                        if (stack.Count > 0)
                        {
                            element.Parent = stack.Peek();
                            stack.Peek().Children.Add(element);
                        }
                        else
                        {
                            root ??= element;
                        }

                        stack.Push(element);
                        break;
                    }
                case EndElementType:
                    if (stack.Count > 0)
                    {
                        stack.Pop();
                    }
                    break;
            }

            offset += (int)chunkSize;
        }

        if (root is null)
        {
            throw new InvalidDataException("Android binary XML has no root element.");
        }

        return new AxmlDocument
        {
            Strings = strings,
            Root = root,
            ResourceIds = resourceIds,
        };
    }

    private static string[] ParseStringPool(byte[] data, int offset)
    {
        var headerSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset + 2));
        var stringCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 8));
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 16));
        var stringsStart = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 20));
        var isUtf8 = (flags & 0x100) != 0;

        if (stringCount < 0 || stringCount > 1_000_000)
        {
            return [];
        }

        var result = new string[stringCount];
        var offsetsStart = offset + headerSize;
        for (var i = 0; i < stringCount; i++)
        {
            var stringOffset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offsetsStart + (i * 4)));
            result[i] = ReadString(data, offset + stringsStart + stringOffset, isUtf8);
        }

        return result;
    }

    private static string ReadString(byte[] data, int offset, bool isUtf8)
    {
        if (isUtf8)
        {
            var length = (int)data[offset++];
            if ((length & 0x80) != 0)
            {
                length = ((length & 0x7F) << 8) | data[offset++];
            }

            var byteLength = (int)data[offset++];
            if ((byteLength & 0x80) != 0)
            {
                byteLength = ((byteLength & 0x7F) << 8) | data[offset++];
            }

            return Encoding.UTF8.GetString(data, offset, byteLength);
        }

        var utf16Length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
        offset += 2;
        if ((utf16Length & 0x8000) != 0)
        {
            utf16Length = (ushort)(((utf16Length & 0x7FFF) << 16) | BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset)));
            offset += 2;
        }

        return Encoding.Unicode.GetString(data, offset, utf16Length * 2);
    }

    private static Dictionary<int, int> ParseResourceMap(byte[] data, int offset, int headerSize, int chunkSize)
    {
        var result = new Dictionary<int, int>();
        var index = 0;
        for (var position = offset + headerSize; position + 4 <= offset + chunkSize; position += 4)
        {
            result[index++] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
        }

        return result;
    }

    private static AxmlElement ParseStartElement(
        byte[] data,
        int offset,
        int headerSize,
        string[] strings,
        IReadOnlyDictionary<int, int> resourceIds)
    {
        var nodeHeaderSize = 16;
        var extStart = offset + nodeHeaderSize;
        var nameIndex = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(extStart + 4));
        var attributeStart = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(extStart + 8));
        var attributeSize = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(extStart + 10));
        var attributeCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(extStart + 12));

        var element = new AxmlElement
        {
            Name = GetString(strings, nameIndex),
            Namespace = string.Empty,
        };

        var attributesStart = extStart + attributeStart;
        for (var i = 0; i < attributeCount; i++)
        {
            var position = attributesStart + (i * attributeSize);
            if (position + 20 > offset + data.Length)
            {
                break;
            }

            var nsIndex = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position));
            var attrNameIndex = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position + 4));
            var rawValueIndex = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(position + 8));
            var dataType = data[position + 15];
            var typedData = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 16));

            var rawValue = rawValueIndex >= 0 ? GetString(strings, rawValueIndex) : null;
            var stringValue = rawValue;
            if (stringValue is null && dataType == 0x03)
            {
                stringValue = GetString(strings, checked((int)typedData));
            }

            resourceIds.TryGetValue(attrNameIndex, out var resourceId);
            element.Attributes.Add(new AxmlAttribute
            {
                Namespace = nsIndex >= 0 ? GetString(strings, nsIndex) : string.Empty,
                Name = GetString(strings, attrNameIndex),
                RawValue = rawValue,
                Type = dataType,
                Data = typedData,
                StringValue = stringValue,
                ResourceId = resourceId != 0 ? resourceId : null,
            });
        }

        return element;
    }

    private static string GetString(string[] strings, int index)
    {
        return index >= 0 && index < strings.Length ? strings[index] : string.Empty;
    }
}
