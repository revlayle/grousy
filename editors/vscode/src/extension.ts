// The Grousy extension (spec 13, M28b): starts `grousy lsp` and shows the target each file is checked for in the
// status bar. Clicking it opens the menu of targets, which the server applies to the file's program.
import * as vscode from "vscode";
import { LanguageClient, LanguageClientOptions, ServerOptions } from "vscode-languageclient/node";

/** What the server last said about a file: its target, whether a platform folder fixes it, and its main file. */
interface Status {
    uri: string;
    target: string;
    fixed: boolean;
    main: string | null;
}

let client: LanguageClient | undefined;
let statusItem: vscode.StatusBarItem;
const statuses = new Map<string, Status>();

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
        documentSelector: [{ scheme: "file", language: "grousy" }],
        // didChangeConfiguration sends the "grousy" settings, so a change of grousy.target reaches the server.
        synchronize: { configurationSection: "grousy" },
        initializationOptions: { target: config.get<string | null>("target") ?? null },
    };
    client = new LanguageClient("grousy", "Grousy", serverOptions, clientOptions);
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
    statusItem.text = `$(chip) ${status?.target ?? "…"}`;
    statusItem.tooltip = !status
        ? "Grousy: checking"
        : status.fixed
          ? `Checked for ${status.target}: the file is in its platform folder`
          : `Checked for ${status.target}${status.main ? ` through ${status.main}` : ", alone"}. Click to choose another target.`;
    statusItem.show();
}

async function chooseTarget(): Promise<void> {
    const editor = vscode.window.activeTextEditor;
    if (!client || !editor || editor.document.languageId !== "grousy") return;
    const status = activeStatus();
    if (status?.fixed) {
        vscode.window.showInformationMessage(
            `This file is in the ${status.target} folder, so it is always checked for ${status.target}.`);
        return;
    }
    const targets: string[] = client.initializeResult?.capabilities.experimental?.targets ?? ["c64", "atari", "apple2", "nes"];
    const reset = "The program's default";
    const picked = await vscode.window.showQuickPick([...targets, reset], {
        placeHolder: `Check ${status?.main ? "this program" : "this file"} for (now ${status?.target ?? "?"})`,
    });
    if (!picked) return;
    await client.sendNotification("grousy/setTarget", {
        textDocument: { uri: editor.document.uri.toString() },
        target: picked === reset ? null : picked,
    });
}
