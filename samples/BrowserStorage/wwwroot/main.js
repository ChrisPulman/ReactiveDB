import { dotnet } from './_framework/dotnet.js';
const status = document.getElementById('status');
async function show(action) {
    try { status.textContent = await action(); } catch (error) { status.textContent = String(error); throw error; }
}
await show(async () => {
    const { runMain, getAssemblyExports, getConfig } = await dotnet.withDiagnosticTracing(false).create();
    const assembly = getConfig().mainAssemblyName;
    const exitCode = await runMain(assembly, []);
    if (exitCode !== 0) throw new Error(`Storage check exited with code ${exitCode}`);
    const { StorageSample, LinkSample } = (await getAssemblyExports(assembly)).ReactiveDB.Browser;
    globalThis.reactivedb = { StorageSample, LinkSample };
    for (const button of document.querySelectorAll('button')) {
        const input = document.getElementById(button.dataset.input);
        button.onclick = () => show(() => StorageSample[button.dataset.method](...(input ? [input.type === 'number' ? input.valueAsNumber : input.value] : [])));
    }
    if (new URLSearchParams(location.search).get('recordVisit') === 'false') {
        return await StorageSample.ReloadAsync();
    }
    return await StorageSample.StartAsync();
});
