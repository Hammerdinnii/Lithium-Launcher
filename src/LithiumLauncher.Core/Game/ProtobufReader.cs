namespace LithiumLauncher.Core.Game;

internal ref struct ProtobufReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _position = 0;

    public int FieldNumber { get; private set; }

    public ulong Number { get; private set; }

    public ReadOnlySpan<byte> Bytes { get; private set; }

    public bool Read()
    {
        if (_position >= _data.Length)
        {
            return false;
        }

        var tag = ReadVarint();
        FieldNumber = checked((int)(tag >> 3));
        Number = 0;
        Bytes = default;
        switch (tag & 7)
        {
            case 0:
                Number = ReadVarint();
                return true;
            case 1:
                Number = BitConverter.ToUInt64(Take(8));
                return true;
            case 2:
                var length = ReadVarint();
                if (length > int.MaxValue)
                {
                    throw new InvalidDataException("A protobuf field is too long.");
                }

                Bytes = Take((int)length);
                return true;
            case 5:
                Number = BitConverter.ToUInt32(Take(4));
                return true;
            default:
                throw new InvalidDataException("An unsupported protobuf field was found.");
        }
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _data.Length - _position)
        {
            throw new InvalidDataException("The protobuf data ended early.");
        }

        var slice = _data.Slice(_position, count);
        _position += count;
        return slice;
    }

    private ulong ReadVarint()
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            var next = Take(1)[0];
            value |= (ulong)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
            {
                return value;
            }
        }

        throw new InvalidDataException("A protobuf number is malformed.");
    }
}
