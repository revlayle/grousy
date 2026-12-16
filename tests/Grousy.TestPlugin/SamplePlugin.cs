using Grousy.Plugins;

namespace Grousy.TestPlugin;

/// <summary>
/// A package's plug-in with one writer, <c>sample.tagged</c>: "GRSY", the first address (low, high), then the image; and one
/// ROM routine, <c>sample.answer</c>: A becomes 42 and the byte at $03FF becomes the number of calls so far in the run.
/// </summary>
public sealed class SamplePlugin : IPlugin
{
    public string Name => "sample";
    public int InterfaceVersion => PluginInterface.Version;
    public IReadOnlyList<IFileWriter> Writers { get; } = [new TaggedWriter()];
    public IReadOnlyList<IRomRoutine> Routines { get; } = [new Answer()];

    private sealed class TaggedWriter : IFileWriter
    {
        public string Name => "sample.tagged";
        public bool HoldsGaps => true;
        public byte[] Write(FileImage image) => [(byte)'G', (byte)'R', (byte)'S', (byte)'Y', (byte)image.First, (byte)(image.First >> 8), .. image.Image];
    }

    /// <summary>The calls so far in a run, shared through <see cref="IRun.Shared"/>.</summary>
    private sealed class Calls { public int Count; }

    private sealed class Answer : IRomRoutine
    {
        public string Name => "sample.answer";
        public IReadOnlyList<string> Settings => [];
        public IReadOnlyList<string> Required => [];
        public bool Prints => false;
        public RoutineCall Bind(RoutineSettings settings) => run =>
        {
            run.Registers.A = 42;
            run.Memory[0x03FF] = (byte)++run.Shared(() => new Calls()).Count;
            return null;
        };
    }
}
