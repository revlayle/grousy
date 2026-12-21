// The Grousy extension (spec 13, M28b): starts `grousy lsp` and shows the build or target each file is checked for in
// the status bar. Clicking it opens the menu of the builds of the nearest grousy.json that use the file, or of the
// targets when none does, which the server applies to the file's program. The server is told when a grousy.json
// changes, so it reads it again.
import * as vscode from "vscode";
import { LanguageClient, LanguageClientOptions, ServerOptions } from "vscode-languageclient/node";

/** What the server last said about a file: its target and build, whether a platform folder fixes the target, and its main file. */
interface Status {
    uri: string;
    target: string;
    build: string | null;
    fixed: boolean;
    main: string | null;
}

/** A build the menu offers (the server's grousy/builds). */
interface Build {
    name: string;
    target: string;
    description?: string;
}

let client: LanguageClient | undefined;
let statusItem: vscode.StatusBarItem;
const statuses = new Map<string, Status>();
/** The targets the server last sent (grousy/targets), after the installed platforms changed; else those it started with. */
let targets: string[] | undefined;

export async function activate(context: vscode.ExtensionContext): Promise<void> {
    statusItem = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 100);
    statusItem.command = "grousy.chooseTarget";
    context.subscriptions.push(
        statusItem,
        vscode.window.onDidChangeActiveTextEditor(showStatus),
        vscode.commands.registerCommand("grousy.chooseTarget", chooseTarget),
        vscode.commands.registerCommand("grousy.restartServer", async () => {
            await stop();
            await start();
        }),
        vscode.workspace.onDidChangeConfiguration(async (e) => {
            if (e.affectsConfiguration("grousy.path")) {
                await stop();
                await start();
            }
        }),
    );
    await start();
}

export async function deactivate(): Promise<void> {
    await stop();
}

async function start(): Promise<void> {
    const config = vscode.workspace.getConfiguration("grousy");
    const command = config.get<string>("path") || "grousy";
    const serverOptions: ServerOptions = { command, args: ["lsp"] };
    const clientOptions: LanguageClientOptions = {
        // Project files too, for hover on their builds (spec 13); the server does not check them as sources.
        documentSelector: [{ scheme: "file", language: "grousy" }, { scheme: "file", pattern: "**/grousy.json" }],
        // didChangeConfiguration sends the "grousy" settings, so a change of grousy.target reaches the server.
        // fileEvents sends workspace/didChangeWatchedFiles when a project file changes (spec 13).
        synchronize: { configurationSection: "grousy", fileEvents: vscode.workspace.createFileSystemWatcher("**/grousy.json") },
        initializationOptions: { target: config.get<string | null>("target") ?? null },
    };
    targets = undefined;
    client = new LanguageClient("grousy", "Grousy", serverOptions, clientOptions);
    // The installed platforms changed (spec 13): the menu offers the new list.
    client.onNotification("grousy/targets", (p: { targets: string[] }) => { targets = p.targets; });
    client.onNotification("grousy/status", (status: Status) => {
        statuses.set(status.uri, status);
        showStatus();
    });
    try {
        await client.start();
    } catch (e) {
        client = undefined;
        vscode.window.showErrorMessage(
            `Grousy: could not start '${command} lsp' (${e}). Set grousy.path to the grousy compiler.`);
    }
}

async function stop(): Promise<void> {
    const running = client;
    client = undefined;
    statuses.clear();
    if (running) await running.stop();
}

/** The status of the active editor's file, as the server reported it after its last check. */
function activeStatus(): Status | undefined {
    const editor = vscode.window.activeTextEditor;
    if (!editor || editor.document.languageId !== "grousy") return undefined;
    const uri = editor.document.uri.toString();
    for (const [key, status] of statuses) {
        if (vscode.Uri.parse(key).toString() === uri) return status;
    }
    return undefined;
}

function showStatus(): void {
    const editor = vscode.window.activeTextEditor;
    if (!editor || editor.document.languageId !== "grousy") {
        statusItem.hide();
        return;
    }
    const status = activeStatus();
    statusItem.text = `$(chip) ${status ? (status.build ?? status.target) : "…"}`;
    const what = status?.build ? `build ${status.build} (${status.target})` : status?.target;
    statusItem.tooltip = !status
        ? "Grousy: checking"
        : status.fixed && !status.build
          ? `Checked for ${status.target}: the file is in its platform folder`
          : `Checked as ${what}${status.main ? ` through ${status.main}` : ", alone"}. Click to choose another.`;
    statusItem.show();
}

async function chooseTarget(): Promise<void> {
    const editor = vscode.window.activeTextEditor;
    if (!client || !editor || editor.document.languageId !== "grousy") return;
    const status = activeStatus();
    const uri = editor.document.uri.toString();
    const reply = await client.sendRequest<{ builds: Build[] }>("grousy/builds", { textDocument: { uri } });
    if (reply.builds.length > 0) {
        const reset = "The project's default";
        const picked = await vscode.window.showQuickPick(
            [...reply.builds.map((b) => ({ label: b.name, description: b.target, detail: b.description })), { label: reset }],
            { placeHolder: `Check this file as the build (now ${status?.build ?? "?"})` });
        if (!picked) return;
        await client.sendNotification("grousy/setTarget", { textDocument: { uri }, build: picked.label === reset ? null : picked.label });
        return;
    }
    if (status?.fixed) {
        vscode.window.showInformationMessage(
            `This file is in the ${status.target} folder, so it is always checked for ${status.target}.`);
        return;
    }
    const offered: string[] = targets ?? client.initializeResult?.capabilities.experimental?.targets ?? ["c64", "atari", "apple2", "nes"];
    const reset = "The program's default";
    const picked = await vscode.window.showQuickPick([...offered, reset], {
        placeHolder: `Check ${status?.main ? "this program" : "this file"} for (now ${status?.target ?? "?"})`,
    });
    if (!picked) return;
    await client.sendNotification("grousy/setTarget", {
        textDocument: { uri: editor.document.uri.toString() },
        target: picked === reset ? null : picked,
    });
}
