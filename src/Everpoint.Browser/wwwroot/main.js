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
// Text boxes type into a hidden field of Avalonia's. An iPhone brings up the keyboard only for a field focused during the
// tap itself, while Avalonia focuses it a moment later: going from one text box straight to another left no keyboard.
// Between two text boxes Avalonia also focuses its own container for a moment, which puts the keyboard away. So: going
// from text box to text box the focus stays on the field, the field is focused once more when the tap ends, and it is
// hidden (which also puts the keyboard away) only when no text box takes over.
// Chrome on an iPhone is Safari inside, so the same goes for it.
new MutationObserver((_, observer) => {
  const field = document.querySelector(".avalonia-input-element");
  if (!field) return;
  observer.disconnect();
  let hiding = 0;
  const typing = () => field.style.display !== "none" && !hiding;
  // the container's focus waits a moment: if the field is focused again meanwhile, it isn't needed
  const container = field.parentElement, focus = HTMLElement.prototype.focus;
  let leaving = 0;
  container.focus = function (...options) {
    clearTimeout(leaving);
    if (document.activeElement === field && typing()) leaving = setTimeout(() => focus.apply(this, options), 0);
    else focus.apply(this, options);
  };
  field.focus = function (...options) {
    clearTimeout(leaving);
    focus.apply(this, options);
  };
  // A field that already has the focus without a keyboard (a dialog focuses its first text box by itself, or the keyboard
  // was put away) doesn't bring it up when focused again: it has to lose the focus first, within the tap.
  const keyboardUp = () => visualViewport && visualViewport.height < innerHeight * 0.8;
  addEventListener("touchend", () => {
    if (!typing() || keyboardUp()) return;
    if (document.activeElement === field) field.blur();
    field.focus({ preventScroll: true });
  }, { capture: true, passive: true });
  let display, kind = Object.getPrototypeOf(field.style);
  while (kind && !(display = Object.getOwnPropertyDescriptor(kind, "display"))) kind = Object.getPrototypeOf(kind);
  if (!display?.set) return;
  Object.defineProperty(field.style, "display", {
    configurable: true,
    get() { return display.get.call(this); },
    set(value) {
      clearTimeout(hiding);
      hiding = 0;
      if (value === "none" && document.activeElement === field)
        hiding = setTimeout(() => { hiding = 0; display.set.call(this, "none"); }, 150);
      else display.set.call(this, value);
    },
  });
}).observe(document.getElementById("out"), { childList: true, subtree: true });

// …but not when Back returns to the address the app was opened with, link and all: that is the app's own history
let popped = -1000;
addEventListener("popstate", () => { popped = performance.now(); });
addEventListener("hashchange", () => { if (performance.now() - popped > 300 && /^#[pt]=/.test(location.hash)) location.reload(); });

// The bar under the loading text. Counted in unpacked bytes: the download's own size isn't known to the page.
const TOTAL_BYTES = 0; // tools/publish_web.sh writes the size of this build here; 0 = no bar
const bar = document.getElementById("progress");
let received = 0;
const loadingTexts = {
  uk: ["Завантаження Everpoint…", "Так довго лише першого разу"],
  de: ["Everpoint wird geladen…", "So lange dauert es nur beim ersten Mal"],
  fr: ["Chargement d’Everpoint…", "C’est aussi long seulement la première fois"],
};
if (loadingTexts[language]) {
  document.getElementById("loading").textContent = loadingTexts[language][0];
  document.getElementById("patience").textContent = loadingTexts[language][1];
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
// A build can reuse a file's name for new contents, and the browser keeps the old one for a year. And a file asked
// for while a new version is still spreading over the servers can come back as the page itself (the site answers
// unknown addresses with it), kept for a year too, by the browser and by the server nearby. Either way (a failed
// check, an error, a page instead of the file) it is fetched once more, past both caches.
function load(type, name, url, integrity) {
  if (!TOTAL_BYTES || !/\.(wasm|dat)$/.test(name)) return null; // null right away, not a promise: the default
  return loadChecked(type, url, integrity);
}

// once in a while at most: the page while a new version is spreading can be the old one for a minute
function reloadSoon() {
  const last = Number(sessionStorage.getItem("reloadedForFiles") || 0);
  if (Date.now() - last < 60000) return;
  sessionStorage.setItem("reloadedForFiles", String(Date.now()));
  setTimeout(() => location.reload(), 3000);
}

async function loadChecked(type, url, integrity) {
  const options = type === "dotnetwasm" || !integrity ? {} : { integrity };
  const fresh = () => fetch(url + (url.includes("?") ? "&" : "?") + "fresh=" + Date.now(), { ...options, cache: "reload" });
  const wrong = response => !response.ok || (response.headers.get("content-type") || "").includes("text/html");
  let response;
  try { response = await fetch(url, options); } catch { response = null; }
  if (!response || wrong(response)) response = await fresh();
  if (wrong(response)) reloadSoon(); // not there at all: this page is older than the site, a new one names new files
  if (response.ok && response.body) count(response.clone()).catch(() => { });
  return response;
}

// The app has started: said once a day, so the site can count how many people use it. Only the day's first start
// is sent, with whether this browser was here before and whether it is a phone; nothing that tells anyone apart.
function hello() {
  try {
    const day = new Date().toISOString().slice(0, 10), last = localStorage.getItem("everpoint.seen");
    if (last === day) return;
    localStorage.setItem("everpoint.seen", day);
    const phone = matchMedia("(pointer: coarse)").matches && Math.min(screen.width, screen.height) < 600;
    fetch("/api/hello", { method: "POST", headers: { "content-type": "application/json" }, body: JSON.stringify({ first: last === null, phone }), keepalive: true }).catch(() => { });
  } catch { }
}

// the translations are small: always loaded, so switching the language needs nothing more than a reload
let builder = dotnet.withDiagnosticTracing(false).withApplicationArgumentsFromQuery()
  .withConfig({ loadAllSatelliteResources: true }).withResourceLoader(load);
if (language) builder = builder.withApplicationCulture(language);
const runtime = await builder.create();
hello();
const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.href]);
