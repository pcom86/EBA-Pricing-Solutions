import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const here = path.dirname(fileURLToPath(import.meta.url));
const repositoryRoot = path.resolve(here, "../../../../");
const webRoot = path.resolve(here, "../TenderTool.Web");
const apiRoot = path.join(repositoryRoot, "BackendEngine");
const pythonVenv = path.join(repositoryRoot, ".venv", "Scripts", "python.exe");
const python = process.env.PYTHON || (existsSync(pythonVenv) ? pythonVenv : "python");
const webDll = path.join(webRoot, "bin", "Release", "net8.0", "TenderTool.Web.dll");

function isolatedEnvironment(work, apiOrigin) {
  const allowed = /^(PATH|PATHEXT|SYSTEMROOT|WINDIR|COMSPEC|DOTNET_ROOT|DOTNET_ROOT\(X86\)|PROCESSOR_ARCHITECTURE|PROCESSOR_ARCHITEW6432|PROCESSOR_IDENTIFIER|NUMBER_OF_PROCESSORS)$/i;
  const env = Object.fromEntries(Object.entries(process.env).filter(([key]) => allowed.test(key)));
  return {
    ...env,
    HOME: work,
    USERPROFILE: work,
    LOCALAPPDATA: work,
    APPDATA: work,
    TEMP: work,
    TMP: work,
    DOTNET_CLI_HOME: work,
    ASPNETCORE_ENVIRONMENT: "Development",
    LocalAutosave__ListenUrl: "http://127.0.0.1:0",
    LocalAutosave__DatabasePath: path.join(work, "autosave.db"),
    TENDERTOOL_REFERENCE_DB: path.join(work, "reference.db"),
    GAP_AUTOSAVE_DATABASE_PATH: path.join(work, "api-autosaves.sqlite3"),
    ...(apiOrigin ? { PricingApi__BaseUrl: apiOrigin } : {})
  };
}

function waitForApiServer(server, diagnostics) {
  return new Promise((resolve, reject) => {
    let settled = false;
    const timer = setTimeout(() => finish(new Error("FastAPI startup timed out")), 60000);
    const onError = error => finish(error);
    const onExit = code => finish(new Error(`FastAPI exited during startup (${code})`));
    const read = chunk => {
      diagnostics.api = (diagnostics.api + chunk.toString()).slice(-16000);
      const match = diagnostics.api.match(/Uvicorn running on (http:\/\/127\.0\.0\.1:\d+)/);
      if (match) finish(null, match[1]);
    };
    function finish(error, origin) {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      server.removeListener("error", onError);
      server.removeListener("exit", onExit);
      if (error) reject(error);
      else resolve(origin);
    }
    server.once("error", onError);
    server.once("exit", onExit);
    server.stdout.on("data", read);
    server.stderr.on("data", read);
  });
}

function waitForServer(server, diagnostics) {
  return new Promise((resolve, reject) => {
    let settled = false;
    const timer = setTimeout(() => finish(new Error("Server startup timed out")), 60000);
    const onError = error => finish(error);
    const onExit = code => finish(new Error(`Server exited during startup (${code})`));
    const read = chunk => {
      diagnostics.server = (diagnostics.server + chunk.toString()).slice(-16000);
      const match = diagnostics.server.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/);
      if (match) finish(null, match[1]);
    };
    function finish(error, origin) {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      server.removeListener("error", onError);
      server.removeListener("exit", onExit);
      if (error) reject(error);
      else resolve(origin);
    }
    server.once("error", onError);
    server.once("exit", onExit);
    server.stdout.on("data", read);
    server.stderr.on("data", read);
  });
}

async function stopServer(server) {
  if (!server?.pid || server.exitCode !== null || server.signalCode !== null) return;
  await new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      server.removeListener("exit", onExit);
      reject(new Error(`Server process ${server.pid} did not stop within 10 seconds`));
    }, 10000);
    const onExit = () => {
      clearTimeout(timer);
      resolve();
    };
    server.once("exit", onExit);
    if (!server.kill()) {
      clearTimeout(timer);
      server.removeListener("exit", onExit);
      reject(new Error(`Failed to stop server process ${server.pid}`));
    }
  });
}

async function isolatedTest(t, run, { schemeReference = false } = {}) {
  const work = await mkdtemp(path.join(tmpdir(), "tender-tool-browser-"));
  const diagnostics = { api: "", server: "", browser: [] };
  let apiServer;
  let server;
  let browser;
  let apiStopped = false;
  let serverStopped = false;
  try {
    if (schemeReference) {
      const exporter = path.resolve(here, "../../pyside6/tools/export_scheme_reference_data.py");
      const snapshot = spawnSync(python, [exporter, "--output-dir", work], { encoding: "utf8" });
      if (snapshot.status !== 0) throw new Error(`Reference export failed: ${snapshot.stderr}`);
      const bootstrap = path.resolve(here, "../TenderTool.ReferenceBootstrap/bin/Release/net8.0/TenderTool.ReferenceBootstrap.dll");
      const result = spawnSync("dotnet", [bootstrap, path.join(work, "scheme_reference_data.json"),
        path.join(work, "scheme_reference_data.sha256"), path.join(work, "reference.db"),
        "Synthetic browser test"], { encoding: "utf8" });
      if (result.status !== 0) throw new Error(`Reference bootstrap failed: ${result.stderr}`);
    }
    apiServer = spawn(python, [
      "-m", "uvicorn", "pricing_api:create_app", "--factory",
      "--host", "127.0.0.1", "--port", "0"
    ], {
      cwd: apiRoot,
      env: isolatedEnvironment(work),
      stdio: ["ignore", "pipe", "pipe"]
    });
    const apiOrigin = await waitForApiServer(apiServer, diagnostics);
    server = spawn("dotnet", [webDll], {
      cwd: webRoot,
      env: isolatedEnvironment(work, apiOrigin),
      stdio: ["ignore", "pipe", "pipe"]
    });
    const origin = await waitForServer(server, diagnostics);
    browser = await chromium.launch();
    const context = await browser.newContext({ acceptDownloads: true });
    const page = await context.newPage();
    page.on("pageerror", error => diagnostics.browser.push(error.message));
    await run({ page, origin, work, diagnostics });
    assert.deepEqual(diagnostics.browser, [], "Unexpected browser errors");
  } catch (error) {
    t.diagnostic(
      `FastAPI output:\n${diagnostics.api}\nBlazor output:\n${diagnostics.server}`
      + `\nBrowser errors:\n${diagnostics.browser.join("\n")}`
    );
    throw error;
  } finally {
    const errors = [];
    try { if (browser) await browser.close(); } catch (error) { errors.push(error); }
    try { await stopServer(server); serverStopped = true; } catch (error) { errors.push(error); }
    try { await stopServer(apiServer); apiStopped = true; } catch (error) { errors.push(error); }
    if (serverStopped && apiStopped) {
      try { await rm(work, { recursive: true, force: true }); } catch (error) { errors.push(error); }
    }
    if (errors.length) throw new AggregateError(errors, `Cleanup failed; temporary directory: ${work}`);
  }
}

test("website starts on an isolated loopback port", async t => isolatedTest(t, async ({ page, origin }) => {
  const response = await page.goto(`${origin}/setup`);
  assert.equal(response.status(), 200);
  await page.waitForFunction(() => document.title.includes("Tender Tool"));
  assert.match(await page.title(), /Tender Tool/);
  assert.equal(new URL(page.url()).hostname, "127.0.0.1");
  await page.getByRole("navigation", { name: "Main navigation" }).waitFor();
  await page.getByRole("link", { name: "Members", exact: true }).waitFor();
}));

test("main navigation reaches the member and setup pages", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(origin);
  await page.getByRole("link", { name: "Members", exact: true }).click();
  await page.getByRole("heading", { name: "Member data" }).waitFor();
  await page.getByRole("link", { name: "Setup", exact: true }).click();
  await page.waitForURL("**/setup");
  await page.getByRole("link", { name: "Summary", exact: true }).click();
  await page.waitForURL(origin + "/");
  await page.getByRole("heading", { name: "Extracted structure (as read from the tender)" }).waitFor();
}));

test("scheme highlights and clears a required field", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/scheme`);
  const name = page.locator("#scheme-name");
  await name.waitFor();
  await name.fill("Synthetic scheme");
  await name.blur();
  await page.getByText(/Saved locally at/).waitFor();
  await name.fill("");
  await name.blur();
  await page.waitForFunction(() => document.querySelector("#scheme-name")?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await name.getAttribute("aria-describedby")}`).textContent(), /Scheme name is required/);
  assert.equal(await name.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  for (const id of ["scheme-commencement", "scheme-broker", "scheme-doer", "scheme-checker", "scheme-region", "scheme-industry"]) {
    const field = page.locator(`#${id}`);
    assert.equal(await field.getAttribute("aria-invalid"), "true", `${id} must be accessible`);
    assert.ok(await field.getAttribute("aria-describedby"));
  }
  await name.fill("Corrected scheme");
  await name.blur();
  await page.waitForFunction(() => !document.querySelector("#scheme-name")?.hasAttribute("aria-invalid"));
  await page.getByRole("button", { name: "New quote", exact: true }).click();
  await page.getByRole("button", { name: "Create quote", exact: true }).click();
  await page.getByRole("group", { name: "Active quote" }).getByRole("button", { name: "Quote 2" }).waitFor();
  await page.waitForFunction(() => document.querySelector("#scheme-name")?.value === "Corrected scheme");
  await name.fill("");
  await name.blur();
  await page.waitForFunction(() => document.querySelector("#scheme-name")?.getAttribute("aria-invalid") === "true");
  await page.getByRole("group", { name: "Active quote" }).getByRole("button", { name: "Quote 1" }).click();
  await page.waitForFunction(() => document.querySelector("#scheme-name")?.value === "Corrected scheme");
  assert.equal(await name.getAttribute("aria-invalid"), null);
  await page.getByRole("group", { name: "Active quote" }).getByRole("button", { name: "Quote 2" }).click();
  await page.waitForFunction(() => document.querySelector("#scheme-name")?.getAttribute("aria-invalid") === "true");
}, { schemeReference: true }));

test("validation summary navigates between pages to reliable fields", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(origin);
  const summary = page.getByRole("region", { name: "Scheme and setup validation" });
  await summary.getByRole("button", { name: "Go to first error" }).click();
  await page.waitForURL("**/scheme");
  await page.waitForFunction(() => document.activeElement?.id === "scheme-name");
  const name = page.locator("#scheme-name");
  assert.equal(await name.getAttribute("aria-invalid"), "true");
  await page.getByRole("button", { name: /Broker name is required/ }).click();
  await page.waitForFunction(() => document.activeElement?.id === "scheme-broker");
  await page.getByRole("link", { name: "Setup", exact: true }).click();
  await page.locator("#category-count").fill("2");
  await page.locator("#category-count").blur();
  const first = page.locator("#category-name-1000");
  const second = page.locator("#category-name-1001");
  await first.fill("Same synthetic category"); await first.blur();
  await second.fill("Same synthetic category"); await second.blur();
  await page.waitForFunction(() => document.querySelector("#category-name-1001")?.getAttribute("aria-invalid") === "true");
  await page.getByRole("link", { name: "Summary", exact: true }).click();
  await page.waitForURL(origin + "/");
  await page.getByRole("region", { name: "Scheme and setup validation" })
    .getByRole("button", { name: /Duplicate category name/ }).click();
  await page.waitForURL("**/setup");
  await page.waitForFunction(() => document.activeElement?.id === "category-name-1001");
}, { schemeReference: true }));

test("unavailable cross-page validation target reports failure", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(origin);
  await page.getByRole("button", { name: "Go to first error" }).click();
  await page.waitForURL("**/scheme");
  await page.getByText("The affected field is not currently available.", { exact: true }).waitFor();
}));

test("premium refund validation identifies and clears the affected field", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/setup`);
  await page.getByRole("checkbox", { name: "Premium Refund Option" }).check();
  const period = page.locator("#premium-refund-period");
  await period.evaluate(element => {
    element.value = "";
    element.dispatchEvent(new Event("change", { bubbles: true }));
  });
  await page.waitForFunction(() => document.querySelector("#premium-refund-period")?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await period.getAttribute("aria-describedby")}`).textContent(), /Must be one of/);
  await page.getByRole("button", { name: /period: Must be one of/ }).click();
  await page.waitForFunction(() => document.activeElement?.id === "premium-refund-period");
  const valid = await period.locator("option:not([disabled])").first().getAttribute("value");
  await period.selectOption(valid);
  await page.waitForFunction(() => !document.querySelector("#premium-refund-period")?.hasAttribute("aria-invalid"));
}));

test("setup highlights and navigates category validation errors", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/setup`);
  const count = page.locator("#category-count");
  await count.fill("");
  await count.blur();
  await page.waitForFunction(() => document.querySelector("#category-count")?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await count.getAttribute("aria-describedby")}`).textContent(), /whole number/);
  await count.fill("2");
  await count.blur();
  await page.waitForFunction(() => !document.querySelector("#category-count")?.hasAttribute("aria-invalid"));

  const first = page.locator("#category-name-1000");
  const second = page.locator("#category-name-1001");
  await second.waitFor();
  await first.fill("");
  await first.blur();
  await page.waitForFunction(() => document.querySelector("#category-name-1000")?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await first.getAttribute("aria-describedby")}`).textContent(), /Category name is required/);
  await first.fill("Synthetic");
  await first.blur();
  await second.fill("Synthetic");
  await second.blur();
  await page.waitForFunction(() => document.querySelector("#category-name-1001")?.getAttribute("aria-invalid") === "true");
  assert.equal(await first.getAttribute("aria-invalid"), null);
  assert.match(await page.locator(`#${await second.getAttribute("aria-describedby")}`).textContent(), /Duplicate category name/);
  await page.getByRole("button", { name: /Duplicate category name/ }).click();
  await page.waitForFunction(() => document.activeElement?.id === "category-name-1001");
  assert.equal(await second.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  await first.fill("Different");
  await first.blur();
  await page.waitForFunction(() => !document.querySelector("#category-name-1001")?.hasAttribute("aria-invalid"));
}));

test("shared benefit field shows and clears an accessible error", async t => isolatedTest(t, async ({ page, origin }) => {
  const tender = {
    quote_variations_requested: [{ label: "First" }],
    category_tiles: [{
      product: "GLA", category_name: "Synthetic", suggested_quote_ids: [1],
      fields: { cover_type: "Multiple", benefit_multiple: -1, nra: 65 }
    }]
  };
  await page.goto(origin);
  await page.locator("#tender-json").setInputFiles({
    name: "synthetic.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(tender))
  });
  await page.getByRole("button", { name: "Import tender", exact: true }).click();
  await page.getByRole("button", { name: "Apply assignments and save" }).click();
  await page.getByText("Assignment applied and saved locally.").waitFor();
  await page.getByRole("navigation", { name: "Main navigation" }).getByRole("link", { name: "Group Life Assurance" }).click();
  const multiple = page.locator("#benefit_multiple");
  await page.waitForFunction(() => document.querySelector("#benefit_multiple")?.getAttribute("aria-invalid") === "true");
  assert.equal(await multiple.evaluate(input => input.classList.contains("tt-invalid")), true);
  const description = await multiple.getAttribute("aria-describedby");
  assert.ok(description);
  assert.match(await page.locator(`#${description}`).textContent(), /Must be between/);
  await multiple.focus();
  assert.equal(await multiple.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  await multiple.fill("3");
  await multiple.blur();
  await page.waitForFunction(() => !document.querySelector("#benefit_multiple")?.hasAttribute("aria-invalid"));
}));

for (const product of ["GIP", "TIP"]) {
  test(`${product} detail validation identifies and clears the affected field`, async t => isolatedTest(t, async ({ page, origin }) => {
    const tender = {
      quote_variations_requested: [{ label: "First" }],
      category_tiles: [
        { product, category_name: "Synthetic one", suggested_quote_ids: [1], fields: {} },
        { product, category_name: "Synthetic two", suggested_quote_ids: [1], fields: {} }
      ]
    };
    await page.goto(origin);
    await page.locator("#tender-json").setInputFiles({
      name: "synthetic.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(tender))
    });
    await page.getByRole("button", { name: "Import tender", exact: true }).click();
    await page.getByRole("button", { name: "Apply assignments and save" }).click();
    await page.getByText("Assignment applied and saved locally.").waitFor();
    await page.locator(`nav[aria-label="Main navigation"] a[href="benefits/${product.toLowerCase()}"]`).click();
    const field = page.getByLabel("Initial period layer 1 benefit %");
    await field.fill("-5");
    await page.waitForFunction(() => document.querySelector('[aria-label="Initial period layer 1 benefit %"]')?.getAttribute("aria-invalid") === "true");
    assert.equal(await field.getAttribute("data-validation-path"), "initial.layers[1].pct");
    assert.match(await page.locator(`#${await field.getAttribute("aria-describedby")}`).textContent(), /negative|least|greater|non-negative/i);
    const categories = page.getByRole("group", { name: "Allocated categories" }).getByRole("button");
    await categories.nth(1).click();
    await page.waitForFunction(() => !document.querySelector('[aria-label="Initial period layer 1 benefit %"]')?.hasAttribute("aria-invalid"));
    await categories.nth(0).click();
    await page.waitForFunction(() => document.querySelector('[aria-label="Initial period layer 1 benefit %"]')?.getAttribute("aria-invalid") === "true");
    await field.fill("nonnumeric");
    await page.waitForFunction(() => {
      const input = document.querySelector('[aria-label="Initial period layer 1 benefit %"]');
      return document.getElementById(input?.getAttribute("aria-describedby"))?.textContent?.includes("Unparseable");
    });
    assert.match(await page.locator(`#${await field.getAttribute("aria-describedby")}`).textContent(), /Unparseable/);
    await field.fill("25");
    await page.waitForFunction(() => !document.querySelector('[aria-label="Initial period layer 1 benefit %"]')?.hasAttribute("aria-invalid"));
  }));
}

test("ORB thresholds highlight the correct dynamic rows", async t => isolatedTest(t, async ({ page, origin }) => {
  const tender = {
    quote_variations_requested: [{ label: "First" }],
    category_tiles: [{ product: "GLA", category_name: "Synthetic", suggested_quote_ids: [1],
      fields: { cover_type: "Multiple", benefit_multiple: 3, nra: 65, include_orb: "ORB" } }]
  };
  await page.goto(origin);
  await page.locator("#tender-json").setInputFiles({
    name: "synthetic.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(tender))
  });
  await page.getByRole("button", { name: "Import tender", exact: true }).click();
  await page.getByRole("button", { name: "Apply assignments and save" }).click();
  await page.getByText("Assignment applied and saved locally.").waitFor();
  await page.getByRole("navigation", { name: "Main navigation" }).getByRole("link", { name: "Group Life Assurance" }).click();
  const first = page.getByLabel("Band 1 start age");
  const second = page.getByLabel("Band 2 start age");
  await first.fill("not a number"); await first.blur();
  await page.waitForFunction(() => document.querySelector('[aria-label="Band 1 start age"]')?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await first.getAttribute("aria-describedby")}`).textContent(), /retain their previous values/);
  await first.fill("20"); await first.blur();
  await page.waitForFunction(() => !document.querySelector('[aria-label="Band 1 start age"]')?.hasAttribute("aria-invalid"));
  const structure = page.locator('[data-validation-path="benefit_structure"]');
  await structure.selectOption({ label: "Optional Insurance with Flex Options" });
  const flex = page.locator('[data-validation-path="flex_categories.0.multiple"]');
  await flex.fill("invalid"); await flex.blur();
  await page.waitForFunction(() => document.querySelector('[data-validation-path="flex_categories.0.multiple"]')?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await flex.getAttribute("aria-describedby")}`).textContent(), /retain their previous values/);
  await flex.fill("1"); await flex.blur();
  await page.waitForFunction(() => !document.querySelector('[data-validation-path="flex_categories.0.multiple"]')?.hasAttribute("aria-invalid"));
  const level = page.locator('[data-validation-path="max_level_change"]');
  await level.fill("not a number");
  await page.waitForFunction(() => document.querySelector('[data-validation-path="max_level_change"]')?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await level.getAttribute("aria-describedby")}`).textContent(), /Unparseable/);
  await level.fill("2.5");
  await page.waitForFunction(() => !document.querySelector('[data-validation-path="max_level_change"]')?.hasAttribute("aria-invalid"));
  await second.fill("19"); await second.blur();
  await page.waitForFunction(() => document.querySelector('[aria-label="Band 2 start age"]')?.getAttribute("aria-invalid") === "true");
  const details = second.locator("xpath=ancestor::details[1]");
  if (await details.evaluate(element => element.open)) await details.locator("summary").click();
  await page.getByRole("button", { name: /Band 2 threshold must be greater/ }).click();
  await page.waitForFunction(() => document.activeElement?.getAttribute("aria-label") === "Band 2 start age");
  assert.equal(await second.evaluate(input => document.activeElement === input), true);
  await second.fill("30"); await second.blur();
  await page.waitForFunction(() => !document.querySelector('[aria-label="Band 2 start age"]')?.hasAttribute("aria-invalid"));
  const third = page.getByLabel("Band 3 start age");
  await second.fill(""); await second.blur();
  await third.fill("19"); await third.blur();
  await page.waitForFunction(() => document.querySelector('[aria-label="Band 3 start age"]')?.getAttribute("aria-invalid") === "true");
  assert.match(await page.getByRole("button", { name: /Band 3 threshold must be greater/ }).textContent(), /Band 3/);
}));

test("extended-family inclusive overlap and missing ages are highlighted", async t => isolatedTest(t, async ({ page, origin }) => {
  const tender = {
    quote_variations_requested: [{ label: "First" }],
    category_tiles: [{ product: "Extended Family Cover", category_name: "Synthetic", suggested_quote_ids: [1],
      fields: { parents: "Yes" } }]
  };
  await page.goto(origin);
  await page.locator("#tender-json").setInputFiles({
    name: "synthetic.json", mimeType: "application/json", buffer: Buffer.from(JSON.stringify(tender))
  });
  await page.getByRole("button", { name: "Import tender", exact: true }).click();
  await page.getByRole("button", { name: "Apply assignments and save" }).click();
  await page.getByText("Assignment applied and saved locally.").waitFor();
  await page.getByRole("navigation", { name: "Main navigation" }).getByRole("link", { name: "Extended Family Cover" }).click();
  const firstEnd = page.getByLabel("Parents band 1 end age");
  const secondStart = page.getByLabel("Parents band 2 start age");
  const secondEnd = page.getByLabel("Parents band 2 end age");
  await firstEnd.waitFor();
  const end = await secondEnd.inputValue();
  const boundary = await firstEnd.inputValue();
  await secondStart.fill(boundary);
  await page.waitForFunction(() => document.querySelector('[aria-label="Parents band 2 start age"]')?.getAttribute("aria-invalid") === "true");
  assert.equal(await secondEnd.getAttribute("aria-invalid"), "true");
  await page.getByRole("button", { name: /Band 2 overlaps Band 1/ }).click();
  await page.waitForFunction(() => document.activeElement?.getAttribute("aria-label") === "Parents band 2 start age");
  assert.equal(await secondStart.evaluate(input => document.activeElement === input), true);
  await secondStart.fill(String(Number(boundary) + 1));
  await page.waitForFunction(() => !document.querySelector('[aria-label="Parents band 2 start age"]')?.hasAttribute("aria-invalid"));
  await secondEnd.fill("");
  await page.waitForFunction(() => document.querySelector('[aria-label="Parents band 2 end age"]')?.getAttribute("aria-invalid") === "true");
  await secondEnd.fill(end);
  await page.waitForFunction(() => !document.querySelector('[aria-label="Parents band 2 end age"]')?.hasAttribute("aria-invalid"));
  await secondEnd.fill("not a number");
  await page.waitForFunction(() => document.querySelector('[aria-label="Parents band 2 end age"]')?.getAttribute("aria-invalid") === "true");
  assert.match(await page.locator(`#${await secondEnd.getAttribute("aria-describedby")}`).textContent(), /Unparseable/);
  await secondEnd.fill(end);
  await page.waitForFunction(() => !document.querySelector('[aria-label="Parents band 2 end age"]')?.hasAttribute("aria-invalid"));
}));

test("shared invalid styling stays visible on focus", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/setup`);
  await page.evaluate(() => {
    const input = document.createElement("input");
    input.id = "synthetic-validation-field";
    input.className = "form-control tt-invalid";
    input.setAttribute("aria-invalid", "true");
    document.body.append(input);
  });
  const field = page.locator("#synthetic-validation-field");
  await field.focus();
  assert.equal(await field.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  assert.equal(await field.evaluate(input => getComputedStyle(input).backgroundColor), "rgb(250, 233, 234)");
  await field.evaluate(input => { input.classList.remove("tt-invalid"); input.removeAttribute("aria-invalid"); });
  await page.waitForFunction(() => getComputedStyle(document.querySelector("#synthetic-validation-field")).borderColor !== "rgb(164, 38, 44)");
  assert.notEqual(await field.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
}));

test("member validation reports and clears a synthetic member finding", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/members`);
  await page.getByRole("button", { name: "Add row" }).click();
  const name = page.getByLabel("Member Name row 1");
  await name.fill("Synthetic Browser Test");
  await name.press("Tab");
  await page.getByRole("button", { name: "Check data" }).click();
  const findings = page.getByLabel("Member data validation");
  await findings.getByRole("button", { name: /checked 1 members.*[1-9]\d* to investigate/ }).waitFor();
  const gender = page.getByLabel("Gender row 1");
  const cell = gender.locator("..");
  await cell.locator("text=Gender is missing").waitFor();
  await page.getByRole("button", { name: "Next error" }).click();
  await page.waitForFunction(() => document.activeElement?.getAttribute("aria-invalid") === "true");
  assert.equal(await gender.getAttribute("aria-invalid"), "true");
  assert.match(await gender.getAttribute("aria-describedby"), /member-validation-/);
  assert.equal(await gender.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  await gender.focus();
  assert.equal(await gender.evaluate(input => getComputedStyle(input).borderColor), "rgb(164, 38, 44)");
  assert.equal(await gender.evaluate(input => getComputedStyle(input).backgroundColor), "rgb(250, 233, 234)");
  await gender.selectOption({ label: "M" });
  await cell.locator("text=Gender is missing").waitFor({ state: "detached" });
  assert.equal(await gender.getAttribute("aria-invalid"), null);
  assert.equal(await page.url(), `${origin}/members`);
}));

test("imported member errors follow rows after insertion, filtering and deletion", async t => isolatedTest(t, async ({ page, origin }) => {
  await page.goto(`${origin}/members`);
  await page.locator("#census-file").setInputFiles({
    name: "synthetic.csv", mimeType: "text/csv",
    buffer: Buffer.from("Member Name,ID number,Gender\nSynthetic A,,M\nSynthetic B,,\n")
  });
  await page.getByRole("button", { name: "Import CSV" }).click();
  await page.getByLabel("Member Name row 2").waitFor();
  await page.getByRole("button", { name: "Check data" }).click();
  await page.waitForFunction(() => document.querySelector('[aria-label="Gender row 2"]')?.getAttribute("aria-invalid") === "true");
  await page.getByLabel("Annual salary row 2").fill("not numeric");
  await page.getByLabel("Annual salary row 2").press("Tab");
  assert.equal(await page.getByLabel("Gender row 1").getAttribute("aria-invalid"), null);
  await page.getByRole("button", { name: "Add row" }).click();
  await page.getByLabel("Member Name row 3").waitFor();
  await page.getByLabel("Only rows needing attention").check();
  assert.equal(await page.getByLabel("Gender row 2").getAttribute("aria-invalid"), "true");
  await page.getByLabel("Only rows needing attention").uncheck();
  await page.getByLabel("Member Name row 1").locator("xpath=ancestor::tr").getByRole("button", { name: "Remove" }).click();
  await page.getByRole("button", { name: "Delete row", exact: true }).click();
  await page.waitForFunction(() => document.querySelector('[aria-label="Member Name row 1"]')?.value === "Synthetic B");
  assert.equal(await page.getByLabel("Gender row 1").getAttribute("aria-invalid"), "true");
  assert.equal(await page.getByLabel("Annual salary row 1").inputValue(), "not numeric");
  await page.getByLabel("Gender row 1").selectOption({ label: "F" });
  await page.waitForFunction(() => !document.querySelector('[aria-label="Gender row 1"]')?.hasAttribute("aria-invalid"));
}));

test("checker downloads a ZIP containing a CTR and review workbook", async t => isolatedTest(t, async ({ page, origin, work }) => {
  await page.goto(`${origin}/quotes`);
  const [download] = await Promise.all([
    page.waitForEvent("download", { timeout: 30000 }),
    page.getByRole("button", { name: "Download checker package" }).click()
  ]);
  assert.match(download.suggestedFilename(), /_checker\.zip$/i);
  const archive = path.join(work, "checker.zip");
  await download.saveAs(archive);
  const check = [
    "import io, sys, zipfile",
    "with zipfile.ZipFile(sys.argv[1]) as z:",
    " names = z.namelist()",
    " assert z.testzip() is None",
    " assert len(names) == 2 and any(n.endswith('.ctr') for n in names)",
    " assert 'Checker Review.xlsx' in names",
    " with zipfile.ZipFile(io.BytesIO(z.read('Checker Review.xlsx'))) as x:",
    "  assert x.testzip() is None and 'xl/workbook.xml' in x.namelist()"
  ].join("\n");
  const python = process.platform === "win32" ? "python" : "python3";
  const result = spawnSync(python, ["-c", check, archive], { encoding: "utf8" });
  assert.equal(result.status, 0, result.stderr || result.error?.message);
}));
