"use strict";
const element = id => document.getElementById(id);
const utf8 = new TextDecoder("utf-8", { fatal: true });
let archive, files, entries, selected;

function loadArchive() {
    if (archive) return;
    const encoded = element("weightless-payload").textContent;
    const bytes = Uint8Array.fromBase64 ? Uint8Array.fromBase64(encoded) :
        Uint8Array.from(atob(encoded), character => character.charCodeAt(0));
    const view = new DataView(bytes.buffer);
    const index = new Map();
    for (let offset = 0; offset + 30 <= bytes.length && view.getUint32(offset, true) === 0x04034b50;) {
        const length = view.getUint32(offset + 18, true);
        const nameEnd = offset + 30 + view.getUint16(offset + 26, true);
        const start = nameEnd + view.getUint16(offset + 28, true);
        if (view.getUint16(offset + 8, true) !== 0 || start + length > bytes.length || index.size === 4096)
            throw new Error("Unsupported ZIP");
        const name = utf8.decode(bytes.subarray(offset + 30, nameEnd));
        if (index.has(name)) throw new Error("Duplicate archive path");
        index.set(name, bytes.subarray(start, start + length));
        offset = start + length;
    }
    const manifest = JSON.parse(utf8.decode(index.get("manifest.json")));
    entries = new Map(manifest.snapshot.entries.map(entry => [entry.originalPath, entry]));
    files = index;
    archive = bytes;
}

function save(name, bytes) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([bytes], { type: "application/octet-stream" }));
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 10000);
}

function preview(path, pointer) {
    loadArchive();
    const entry = entries.get(path);
    const bytes = files.get(entry?.archivePath ?? path);
    if (!bytes) throw new Error("Evidence path is unavailable");
    const heading = element("filename");
    heading.textContent = path;
    element("identity").textContent = bytes.length + " bytes · " + (entry?.sha256 ?? "Covered by ZIP SHA-256");
    const limit = 64 * 1024;
    let value;
    if (pointer !== undefined && entry?.mediaType === "application/json") {
        let target = JSON.parse(utf8.decode(bytes));
        const keys = pointer ? pointer.slice(1).split("/") : [];
        for (const key of keys) {
            const property = key.replaceAll("~1", "/").replaceAll("~0", "~");
            if (!Object.hasOwn(target, property)) throw new Error("Evidence pointer is unavailable");
            target = target[property];
        }
        const rendered = JSON.stringify(target, null, 2);
        value = rendered.slice(0, limit) + (rendered.length > limit ? "\n… Download the full file." : "");
        heading.textContent += " #" + pointer;
    } else if (entry?.mediaType !== "application/octet-stream") {
        value = utf8.decode(bytes.subarray(0, limit), { stream: bytes.length > limit });
    } else {
        const hex = Array.from(bytes.subarray(0, limit), byte => byte.toString(16).padStart(2, "0"));
        const lines = [];
        for (let offset = 0; offset < hex.length; offset += 16) lines.push(hex.slice(offset, offset + 16).join(" "));
        value = lines.join("\n");
    }
    if (pointer === undefined && bytes.length > limit) value += "\n… Download the full file.";
    const source = element("source");
    source.textContent = value;
    source.scrollTop = 0;
    selected = { path, bytes };
    element("save").hidden = false;
    for (const item of element("inventory").querySelectorAll("a"))
        item.setAttribute("aria-current", String(item.dataset.path === path));
    heading.focus({ preventScroll: true });
}

function filter() {
    const query = element("filter").value.toLowerCase();
    let visible = 0;
    for (const item of element("inventory").children) {
        item.hidden = !item.textContent.toLowerCase().includes(query);
        if (!item.hidden) visible++;
    }
    element("count").textContent = visible + " files";
}

function showError() {
    element("filename").textContent = "Evidence preview unavailable";
    element("identity").textContent = "";
    element("source").textContent = "Recover the archive using the instructions below.";
    element("save").hidden = true;
}

document.addEventListener("click", event => {
    const link = event.target.closest("a[data-path]");
    if (!link) return;
    event.preventDefault();
    try {
        if (!element("inventory").contains(link)) {
            element("filter").value = "";
            filter();
            element("files").scrollIntoView();
        }
        preview(link.dataset.path, link.dataset.pointer);
    } catch { showError(); }
});
element("filter").addEventListener("input", filter);
element("zip").addEventListener("click", () => {
    try { loadArchive(); save("weightless-evidence.zip", archive); }
    catch { showError(); }
});
element("save").addEventListener("click", () => save(selected.path.split("/").pop(), selected.bytes));
element("save-html").addEventListener("click", () => {
    const copy = element("weightless-publication-copy").textContent;
    const template = JSON.parse(copy);
    const zipSlot = "<weightless-embedded-zip/>";
    const copySlot = "<weightless-embedded-copy/>";
    const zip = template.indexOf(zipSlot);
    const self = template.indexOf(copySlot);
    const html = template.slice(0, zip) + element("weightless-payload").textContent +
        template.slice(zip + zipSlot.length, self) + copy + template.slice(self + copySlot.length);
    save("weightless.html", new TextEncoder().encode(html));
});
element("controls").hidden = false;
filter();

for (const group of document.querySelectorAll(".readouts")) {
    const views = Array.from(group.children);
    if (views.length < 2) continue;
    const label = document.createElement("label");
    label.textContent = "Comparison ";
    const control = document.createElement("select");
    label.append(control);
    control.add(new Option("All comparisons", "all"));
    for (const [index, view] of views.entries())
        control.add(new Option(view.querySelector("caption").textContent, String(index)));
    control.addEventListener("change", () => {
        for (const [index, view] of views.entries()) view.hidden = control.value !== "all" && control.value !== String(index);
    });
    group.prepend(label);
}
