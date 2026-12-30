// IndexedDB completion, rather than request success, acknowledges atomic publication.
// The text of an image is "revision:base64". A new version of this layout needs a new database version,
// so that a tab with an older module fails to open the database instead of replacing newer images.
const legacyRevision = "legacy";
function openStore() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open("ReactiveDB", 2);
        request.onupgradeneeded = event => {
            if (event.oldVersion < 1) request.result.createObjectStore("checkpoints");
            request.result.createObjectStore("revisions");
        };
        // A tab with version 1 holds its connection only during one operation, so a blocked upgrade continues.
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}
export async function readImage(name) {
    const db = await openStore();
    try {
        return await new Promise((resolve, reject) => {
            const transaction = db.transaction(["checkpoints", "revisions"], "readonly");
            const stored = transaction.objectStore("checkpoints").get(name);
            const revision = transaction.objectStore("revisions").get(name);
            transaction.oncomplete = () => {
                const image = stored.result;
                if (image === undefined) { resolve(":"); return; }
                const chunks = [];
                for (let offset = 0; offset < image.length; offset += 32768)
                    chunks.push(String.fromCharCode(...image.subarray(offset, offset + 32768)));
                resolve(`${revision.result ?? legacyRevision}:${btoa(chunks.join(""))}`);
            };
            transaction.onabort = () => reject(transaction.error || new Error("IndexedDB read aborted."));
        });
    } finally { db.close(); }
}
// "expected:next:base64" replaces only the expected revision. Plain base64 replaces every image.
export async function writeImage(name, image) {
    const parts = image.split(":");
    const bytes = Uint8Array.from(atob(parts.at(-1)), character => character.charCodeAt(0));
    const next = parts.at(-2) ?? crypto.getRandomValues(new Uint32Array(4)).join("-");
    const expected = parts.at(-3);
    const db = await openStore();
    try {
        await new Promise((resolve, reject) => {
            const transaction = db.transaction(["checkpoints", "revisions"], "readwrite", { durability: "strict" });
            const checkpoints = transaction.objectStore("checkpoints");
            const revisions = transaction.objectStore("revisions");
            let conflict;
            transaction.oncomplete = () => resolve();
            transaction.onabort = () => reject(conflict || transaction.error || new Error("IndexedDB write aborted."));
            // The browser runs write transactions of all tabs one after another, so no save can pass this check at the same time.
            const present = checkpoints.count(name);
            const current = revisions.get(name);
            current.onsuccess = () => {
                if (expected !== undefined && present.result > 0 && (current.result ?? legacyRevision) !== expected) {
                    conflict = new Error("REACTIVEDB_CHECKPOINT_CONFLICT");
                    transaction.abort();
                    return;
                }
                checkpoints.put(bytes, name);
                revisions.put(next, name);
            };
        });
    } finally { db.close(); }
}
