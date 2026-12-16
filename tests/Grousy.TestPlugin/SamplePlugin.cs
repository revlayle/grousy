using Grousy.Plugins;

namespace Grousy.TestPlugin;

/// <summary>A package's plug-in with one writer, <c>sample.tagged</c>: "GRSY", the first address (low, high), then the image.</summary>
public sealed class SamplePlugin : IPlugin
{
    public string Name => "sample";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers { get; } = [new TaggedWriter()];

    private sealed class TaggedWriter : IFileWriter
    {
        public string Name => "sample.tagged";
        public bool HoldsGaps => true;
        public byte[] Write(FileImage image) => [(byte)'G', (byte)'R', (byte)'S', (byte)'Y', (byte)image.First, (byte)(image.First >> 8), .. image.Image];
    }
}
