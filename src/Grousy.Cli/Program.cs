using System.Text;
using Grousy.Compiler.Tools;

// JSON is UTF-8 (RFC 8259): a message that quotes a non-ASCII character reaches the reader whole, not as the
// console code page's '?' (review R3, suggestion 2). UTF8Encoding(false): no byte order mark before the JSON.
// The language server (spec 13) reads and writes the raw streams: JSON-RPC with Content-Length headers.
if (args is ["lsp"]) return Grousy.Compiler.Server.LanguageServer.Run(Console.OpenStandardInput(), Console.OpenStandardOutput(), Grousy.Compiler.GrousyCompiler.DefaultLibraryDirectory, Grousy.Compiler.PlatformCatalog.ForServer(), Grousy.Compiler.PlatformCatalog.UserFolder);
if (args.Contains("--json")) Console.OutputEncoding = new UTF8Encoding(false);
return Cli.Run(args, Console.Out, Console.Error);
