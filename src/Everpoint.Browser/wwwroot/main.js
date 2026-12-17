import { dotnet } from './_framework/dotnet.js';

// the interface language chosen in the app (settings.json, kept in localStorage): the runtime loads that language's
// texts only when it starts in it
function chosenLanguage() {
  try {
    const saved = localStorage.getItem("everpoint:settings.json");
    const settings = saved ? JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(saved), c => c.charCodeAt(0)))) : null;
    return settings?.EffectiveLanguage ?? settings?.Language ?? null;
  } catch { return null; }
}

const language = chosenLanguage();

// a link to another phrase opened in this tab changes only the part after #: the app reads it when it starts
addEventListener("hashchange", () => { if (location.hash.startsWith("#p=")) location.reload(); });

// The bar under the loading text. Counted in unpacked bytes: the download's own size isn't known to the page.
const TOTAL_BYTES = 0; // tools/publish_web.sh writes the size of this build here; 0 = no bar
const bar = document.getElementById("progress");
let received = 0;
if (language === "uk") {
  document.getElementById("loading").textContent = "Завантаження Everpoint…";
  document.getElementById("patience").textContent = "Так довго лише першого разу";
}
async function count(response) {
  const reader = response.body.getReader();
  for (;;) {
    const { done, value } = await reader.read();
    if (done) return;
    received += value.length;
    bar.style.transform = `scaleX(${Math.min(1, received / TOTAL_BYTES)})`;
  }
}
// The app's files, fetched here to follow them as they come. The biggest one goes without the integrity check, which
// would hold it back until its last byte: like this the browser compiles it while it is still on its way.
function load(type, name, url, integrity) {
  if (!TOTAL_BYTES || !/\.(wasm|dat)$/.test(name)) return null;
  return fetch(url, type === "dotnetwasm" || !integrity ? {} : { integrity }).then(response => {
    if (response.ok && response.body) count(response.clone()).catch(() => { });
    return response;
  });
}

// the Ukrainian texts are small: always loaded, so switching the language needs nothing more than a reload
let builder = dotnet.withDiagnosticTracing(false).withApplicationArgumentsFromQuery()
  .withConfig({ loadAllSatelliteResources: true }).withResourceLoader(load);
if (language) builder = builder.withApplicationCulture(language);
const runtime = await builder.create();
const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.href]);
