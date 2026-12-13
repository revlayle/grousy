using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Grousy.Compiler.Server;

/// <summary>
/// JSON-RPC messages framed as the Language Server Protocol frames them: a <c>Content-Length</c> header, a blank
/// line, then that many bytes of UTF-8 JSON (spec 13, M28b).
/// </summary>
internal sealed class JsonRpc(Stream input, Stream output)
{
    private readonly object _writing = new();

    /// <summary>The next message, or null at the end of the input. A body that is not a JSON object throws a <see cref="JsonException"/>.</summary>
    public JsonObject? Read()
    {
        int length = -1;
        while (true)
        {
            string? line = ReadHeaderLine();
            if (line is null) return null;
            if (line.Length == 0) break;
            int colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(line[(colon + 1)..].Trim());
        }
        if (length < 0) return Read();
        var body = new byte[length];
        int read = 0;
        while (read < length)
        {
            int n = input.Read(body, read, length - read);
            if (n == 0) return null;
            read += n;
        }
        return JsonNode.Parse(body) as JsonObject ?? throw new JsonException("The message is not a JSON object.");
    }

    /// <summary>Writes one message; safe to call from several threads.</summary>
    public void Write(JsonObject message)
    {
        byte[] body = Encoding.UTF8.GetBytes(message.ToJsonString());
        byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
        lock (_writing)
        {
            output.Write(header);
            output.Write(body);
            output.Flush();
        }
    }

    // A header line, without its CR LF; null at the end of the input.
    private string? ReadHeaderLine()
    {
        var line = new StringBuilder();
        while (true)
        {
            int b = input.ReadByte();
            if (b < 0) return line.Length == 0 ? null : line.ToString();
            if (b == '\n') return line.ToString().TrimEnd('\r');
            line.Append((char)b);
        }
    }
}
