import { dotnet } from './_framework/dotnet.js';
try {
 const { runMain, getConfig } = await dotnet.withDiagnosticTracing(false).create();
 const exitCode = await runMain(getConfig().mainAssemblyName, []);
 if (exitCode !== 0) throw new Error(`Storage smoke exited with code ${exitCode}`);
 document.getElementById('status').textContent = 'BROWSER_STORAGE_PASS: IndexedDB reopen and .dbrx round trip completed.';
} catch (error) { document.getElementById('status').textContent = String(error) + '\n' + error.stack; throw error; }
