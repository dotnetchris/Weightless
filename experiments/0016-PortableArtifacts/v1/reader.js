"use strict";
const byId = id => document.getElementById(id);
const archive = Uint8Array.from(atob(byId("weightless-payload").textContent), c => c.charCodeAt(0));
const view = new DataView(archive.buffer);
const utf8 = new TextDecoder();
const files = new Map();
// Fixed pilot only. Local headers have known sizes, no descriptors and stored entries.
for (let offset = 0; view.getUint32(offset, true) === 0x04034b50;) {
    const size = view.getUint32(offset + 18, true);
    const nameEnd = offset + 30 + view.getUint16(offset + 26, true);
    const start = nameEnd + view.getUint16(offset + 28, true);
    if (view.getUint16(offset + 8, true) || (view.getUint16(offset + 6, true) & 8)
        || start + size > archive.length) throw Error("Unsupported pilot archive");
    const path = utf8.decode(archive.subarray(offset + 30, nameEnd));
    files.set(path, archive.subarray(start, start + size));
    offset = start + size;
}
function resolve(name) {
    const matches = [...files.keys()].filter(path => path.split("/").pop() === name);
    if (matches.length !== 1) throw Error("Unresolved evidence link " + name);
    return matches[0];
}
const record = name => JSON.parse(utf8.decode(files.get(resolve(name))));
const manifest = record("manifest.json");
const buttons = new Map();
let selected;
function show(path) {
    selected = path;
    for (const [key, button] of buttons) button.setAttribute("aria-pressed", String(key === path));
    const bytes = files.get(path);
    const entry = manifest.snapshot.entries.find(f => f.path === path);
    byId("filename").textContent = path;
    byId("identity").textContent = bytes.length + " bytes · " + (entry?.sha256 ?? "Covered by ZIP hash");
    byId("source").textContent = /\.(wlb|wlp)$/.test(path)
        ? Array.from(bytes, b => b.toString(16).padStart(2,"0")).join(" ")
        : utf8.decode(bytes);
    byId("source").scrollTop = 0;
}
function filter() {
    let count = 0;
    for (const [path, button] of buttons) {
        const visible = path.toLowerCase().includes(byId("search").value.toLowerCase());
        button.style.display = visible ? "block" : "none";
        if (visible) count++;
    }
    byId("count").textContent = count + " files";
}
for (const path of files.keys()) {
    const button = document.createElement("button");
    button.textContent = path;
    button.onclick = () => show(path);
    buttons.set(path, button);
    byId("tree").append(button);
}
byId("search").oninput = filter;
filter();
show("manifest.json");
for (const link of document.querySelectorAll("[data-file]")) {
    const path = resolve(link.dataset.file);
    link.onclick = () => {
        byId("search").value = "";
        filter();
        show(path);
        byId("filename").focus({preventScroll:true});
        byId("files").scrollIntoView();
        byId("tree").scrollTop = buttons.get(path).offsetTop - buttons.get("manifest.json").offsetTop;
    };
}
function save(name, bytes) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([bytes], {type:"application/octet-stream"}));
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 30000);
}
byId("zip").onclick = () => save("initial-0001-0005.zip", archive);
byId("save").onclick = () => save(selected.split("/").pop(), files.get(selected));

function row(id, values) {
    const tr = byId(id).insertRow();
    for (const value of values) tr.insertCell().textContent = value;
    return tr;
}
const outcome = result => result.exceptionType ?? result.value ?? result;
function compare() {
    byId("witnesses").replaceChildren();
    for (const item of record("checked-transfer-v1.json").observations) {
        const pair = item[byId("policy").value];
        const a = outcome(pair.original), b = outcome(pair.candidate);
        const tr = row("witnesses", [item.name, item.a, item.b, item.k, a, b]);
        if (a !== b) tr.lastChild.className = "bad";
    }
}
byId("policy").onchange = compare;
compare();
const rows = record("verification.json").rows;
const baseline = rows.filter(r => r.codec === "Baseline");
const hello = baseline.find(r => r.fixture === "hello-world").observations[0].actual;
byId("hello").textContent = JSON.stringify(hello.output) + "\n" + hello.effects[0].kind;
const cases = baseline.find(r => r.fixture === "buffer-call").observations;
for (const item of cases) byId("case").add(new Option(item.case, item.case));
function trace() {
    const item = cases[byId("case").selectedIndex];
    byId("trace").textContent = "Before  " + JSON.stringify(item.arguments[0]) +
        "\nWrites  " + item.actual.effects.length + "\nAfter   " + JSON.stringify(item.actual.buffers[0]) +
        "\nResult  " + outcome(item.actual);
}
byId("case").value = "load-fails-after-store";
byId("case").onchange = trace;
trace();
for (const item of baseline) {
    const packed = rows.find(r => r.fixture === item.fixture && r.codec === "Packed");
    const saved = item.bytes - packed.bytes;
    const reduction = saved * 100 / item.bytes;
    const tr = row("sizesTable", [item.fixture, item.bytes, packed.bytes, saved, reduction.toFixed(2) + "%"]);
    const bar = document.createElement("meter");
    bar.max = 20;
    bar.value = reduction;
    bar.setAttribute("aria-label", item.fixture + " percentage saved");
    tr.insertCell().append(bar);
}
for (const p of record("guard-v1.json").selected)
    row("probes", [p.name, p.widenedLeft, p.widenedRight, p.transferred ? "Transfer" : "Fallback", outcome(p.guarded)]);
for (const r of record("semantic-cube-v1.json").relationships) {
    const p = document.createElement("p");
    p.textContent = r.id + " · " + r.status + " — " + r.contract;
    byId("relations").append(p);
}
const host = record("timings.json").metadata;
byId("host").textContent = "Run base   " + host.baseRevision + "\nDirty      " + host.dirtyWorktree +
    "\nSource     " + host.sourceSha256 + "\nSDK        " + host.sdk + "\nRuntime    " + host.runtime;
