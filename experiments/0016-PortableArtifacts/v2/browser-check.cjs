"use strict";

const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { createServer } = require("node:http");
const { resolve } = require("node:path");
const { pathToFileURL } = require("node:url");
const { performance } = require("node:perf_hooks");
const { chromium, firefox } = require(process.env.WEIGHTLESS_PLAYWRIGHT || "playwright");

const inputs = process.argv.slice(2);
const hasArithmetic = inputs[0] === "--arithmetic";
const chapterCount = hasArithmetic ? 17 : 16;
const [collection, initial, screenshot, large] = hasArithmetic ? inputs.slice(1) : inputs;
assert(collection && initial, "Pass the collection and first-five HTML paths.");
const hosted = new Map([
    ["/Weightless/", readFileSync(collection)],
    ["/Weightless/initial-experiments.html", readFileSync(initial)]
]);
const server = createServer((request, response) => {
    const content = hosted.get(request.url);
    if (!content) { response.writeHead(404).end(); return; }
    response.writeHead(200, { "Content-Type": "text/html; charset=utf-8" }).end(content);
});

async function main() {
    await new Promise((resolve, reject) => {
        server.once("error", reject);
        server.listen(0, "127.0.0.1", resolve);
    });
    const loopback = "http://127.0.0.1:" + server.address().port;
    for (const engine of [chromium, firefox]) {
        const browser = await engine.launch();
        try {
            const offline = await browser.newContext({ offline: true, viewport: { width: 1280, height: 900 } });
            const page = await offline.newPage();
            const errors = [];
            page.on("pageerror", error => errors.push(error.message));
            page.on("console", message => { if (message.type() === "error") errors.push(message.text()); });
            page.on("request", request => {
                if (!request.url().startsWith("file:")) errors.push("Unexpected request " + request.url());
            });
            const start = performance.now();
            await page.goto(pathToFileURL(resolve(collection)).href);
            await page.locator("#controls").waitFor();
            const startup = Math.round(performance.now() - start);
            assert.equal(await page.locator(".chapter").count(), chapterCount);
            assert(await page.locator(".chapter-index a").evaluateAll((links, count) =>
                links.length === count && links.every(link => document.getElementById(link.hash.slice(1))?.classList.contains("chapter")),
                chapterCount));
            const expected = readFileSync(collection);
            await exactDownload(page, "#save-html", expected);
            await exactDownload(page, "#zip", embeddedZip(expected));
            await page.locator("#experiment-0013 a[data-pointer$='/controls/5']").click();
            assert.match(await page.locator("#source").innerText(), /"change": "append-delta"/);
            assert.match(await page.locator("#source").innerText(), /"value": 11/);
            assert.match(await page.locator("#source").innerText(), /"history": \[/);
            if (hasArithmetic) {
                const chapter = page.locator("#experiment-0017");
                const collision = chapter.getByRole("table", { name: "Inventory collision", exact: true });
                assert.deepEqual(await collision.locator("tbody tr").first().locator("td").allTextContents(),
                    ["Wrapping", "5", "13", "13", "16", "true"]);
                const repeated = chapter.getByRole("table", { name: "Ordered body and grouped control", exact: true });
                assert.deepEqual(await repeated.locator("tbody tr").first().locator("td").allTextContents(),
                    ["Wrapping", "5", "170", "272", "272"]);
                const shifts = chapter.getByRole("table", { name: "Distinguishing inputs across the Int32 domain", exact: true });
                assert.deepEqual(await shifts.locator("tbody tr").filter({ hasText: "shift-5.was" }).locator("td").allTextContents(),
                    ["shift-5.was", "0", "4"]);
                const sizes = chapter.getByRole("table", { name: "Two programs on the existing WAS and WAR host", exact: true });
                assert.deepEqual(await sizes.locator("tbody tr").last().locator("td").allTextContents(),
                    ["Outcome and operation", "direct-wrapping.was", "alternating-4-checked.repeat.war", "24", "23", "1", "4.17"]);
                await chapter.locator("a[data-pointer='/finding/evidence/inventoryControls']").click();
                assert.match(await page.locator("#source").innerText(), /"callerEqual": false/);
            }
            const searchStart = performance.now();
            await page.locator("#filter").fill("baseline-v1/add-checked.wlb");
            assert.equal(await page.locator("#inventory li:visible").count(), 1);
            const search = Math.round(performance.now() - searchStart);
            await page.locator("#inventory li:visible a").focus();
            await page.keyboard.press("Enter");
            assert.match(await page.locator("#source").innerText(), /^57 4c 42/);
            await exactDownload(page, "#save", readFileSync("experiments/0001-Addition/baseline-v1/add-checked.wlb"));
            for (const width of [390, 1280]) {
                await page.setViewportSize({ width, height: 900 });
                assert(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
            }
            if (screenshot && engine === chromium) {
                await page.evaluate(() => scrollTo(0, 0));
                await page.screenshot({ path: screenshot });
            }

            await page.goto(pathToFileURL(resolve(initial)).href);
            assert.equal(await page.locator(".chapter").count(), 5);
            assert.equal(await page.locator("#inventory li").count(), 51);
            const choices = page.locator("#experiment-0001 select");
            await choices.selectOption({ label: "Checked arithmetic" });
            const checked = page.locator("#experiment-0001 .readout:visible tbody");
            assert.equal(await checked.locator("tr").count(), 4);
            assert.equal(await checked.locator("td", { hasText: "OverflowException" }).count(), 4);
            await choices.selectOption({ label: "Wrapping arithmetic" });
            for (const row of await page.locator("#experiment-0001 .readout:visible tbody tr").all()) {
                const cells = await row.locator("td").allTextContents();
                assert.equal(cells[4], cells[5]);
            }
            assert.match(await page.locator("#experiment-0002").innerText(), /\\r\\n/);
            const buffer = page.locator("#experiment-0003 table").first();
            const afterStore = buffer.getByRole("row").filter({ hasText: "load-fails-after-store" });
            const failedStore = buffer.getByRole("row").filter({ hasText: /^store-fails/ });
            assert.match(await afterStore.innerText(), /IndexOutOfRangeException\s+\[\s*\[\s*10,\s*99,\s*30/);
            assert.match(await failedStore.innerText(), /IndexOutOfRangeException\s+\[\s*\[\s*10,\s*20,\s*30/);
            assert.match(await page.locator("#experiment-0004").innerText(), /334/);
            assert.match(await page.locator("#experiment-0005").innerText(), /1,331/);
            assert.deepEqual(errors, []);
            await offline.close();

            const plain = await browser.newContext({ javaScriptEnabled: false, offline: true });
            const staticPage = await plain.newPage();
            await staticPage.goto(pathToFileURL(resolve(initial)).href);
            assert.equal(await staticPage.locator("#experiment-0001 .readout:visible").count(), 5);
            assert.match(await staticPage.locator("#replay").innerText(), /standard padded base64/);
            await plain.close();

            const online = await browser.newPage();
            await online.route("**/*", route => route.request().url().startsWith(loopback + "/")
                ? route.continue() : route.abort());
            await online.goto(loopback + "/Weightless/#experiment-0013");
            assert.equal(await online.locator(".chapter").count(), chapterCount);
            assert.equal(await online.locator(":target").getAttribute("id"), "experiment-0013");
            await exactDownload(online, "#save-html", expected);
            await exactDownload(online, "#zip", embeddedZip(expected));
            if (hasArithmetic) {
                await online.goto(loopback + "/Weightless/#experiment-0017");
                assert.equal(await online.locator(":target").getAttribute("id"), "experiment-0017");
                assert.match(await online.locator(":target").innerText(), /-2147483574/);
            }
            await online.goto(loopback + "/Weightless/initial-experiments.html");
            assert.equal(await online.locator(".chapter").count(), 5);
            await exactDownload(online, "#save-html", readFileSync(initial));
            await online.close();
            console.log(engine.name(), browser.version(), { startupMs: startup, filterMs: search });
            if (large) await checkLarge(browser, engine.name());
        } finally { await browser.close(); }
    }
}

async function checkLarge(browser, engine) {
    const page = await browser.newPage({ offline: true });
    const start = performance.now();
    await page.goto(pathToFileURL(resolve(large)).href);
    await page.locator("#controls").waitFor();
    const startup = Math.round(performance.now() - start);
    const searchStart = performance.now();
    await page.locator("#filter").fill("piece");
    assert.equal(await page.locator("#inventory li:visible").count(), 3);
    const search = Math.round(performance.now() - searchStart);
    const downloadStart = performance.now();
    await exactDownload(page, "#zip", embeddedZip(readFileSync(large)));
    const heap = await page.evaluate(() => performance.memory?.usedJSHeapSize ?? null);
    console.log(engine, "near-limit", { startupMs: startup, filterMs: search,
        archiveDownloadAndCompareMs: Math.round(performance.now() - downloadStart), reportedJsHeapBytes: heap });
    await page.close();
}

function embeddedZip(html) {
    const text = html.toString("utf8");
    const marker = '<script id="weightless-payload" type="application/octet-stream">';
    const start = text.indexOf(marker) + marker.length;
    return Buffer.from(text.slice(start, text.indexOf("</script>", start)), "base64");
}

async function exactDownload(page, selector, bytes) {
    const [download] = await Promise.all([page.waitForEvent("download"), page.locator(selector).click()]);
    assert.deepEqual(readFileSync(await download.path()), bytes);
}

main().catch(error => { console.error(error); process.exitCode = 1; }).finally(() => server.close());
