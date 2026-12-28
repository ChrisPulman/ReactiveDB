// IndexedDB completion, rather than request success, acknowledges atomic publication.
function openStore() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open("ReactiveDB", 1);
        request.onupgradeneeded = () => request.result.createObjectStore("checkpoints");
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
        request.onblocked = () => reject(new Error("ReactiveDB IndexedDB upgrade is blocked."));
    });
}
export async function readImage(name) {
    const db = await openStore();
    try {
        return await new Promise((resolve, reject) => {
            const transaction = db.transaction("checkpoints", "readonly");
            const request = transaction.objectStore("checkpoints").get(name);
            let image;
            request.onsuccess = () => { image = request.result; };
            transaction.oncomplete = () => {
                if (image === undefined) { resolve(""); return; }
                const chunks = [];
                for (let offset = 0; offset < image.length; offset += 32768)
                    chunks.push(String.fromCharCode(...image.subarray(offset, offset + 32768)));
                resolve(btoa(chunks.join("")));
            };
            transaction.onabort = () => reject(transaction.error || new Error("IndexedDB read aborted."));
        });
    } finally { db.close(); }
}
export async function writeImage(name, image) {
    const binary = atob(image);
    const bytes = Uint8Array.from(binary, character => character.charCodeAt(0));
    const db = await openStore();
    try {
        await new Promise((resolve, reject) => {
            const transaction = db.transaction("checkpoints", "readwrite", { durability: "strict" });
            transaction.oncomplete = () => resolve();
            transaction.onabort = () => reject(transaction.error || new Error("IndexedDB write aborted."));
            transaction.objectStore("checkpoints").put(bytes, name);
        });
    } finally { db.close(); }
}
