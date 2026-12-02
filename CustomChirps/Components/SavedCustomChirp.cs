using Colossal.Serialization.Entities;
using Unity.Entities;

namespace CustomChirps.Components
{
    // Versioned metadata for the four concatenated UTF-8 values in the buffer.
    // Native Chirp/ChirpEntity serialization owns sender and link Entity remaps.
    public struct SavedCustomChirp : IComponentData, ISerializable
    {
        public int Version;
        public int KeyBytes;
        public int SenderNameBytes;
        public int TextBytes;
        public int PortraitSourceBytes;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(Version);
            writer.Write(KeyBytes);
            writer.Write(SenderNameBytes);
            writer.Write(TextBytes);
            writer.Write(PortraitSourceBytes);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out Version);
            reader.Read(out KeyBytes);
            reader.Read(out SenderNameBytes);
            reader.Read(out TextBytes);
            reader.Read(out PortraitSourceBytes);
        }
    }

    [InternalBufferCapacity(0)]
    public struct SavedCustomChirpByte : IBufferElementData, ISerializable
    {
        public byte Value;
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(Value);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader => reader.Read(out Value);
    }
}
