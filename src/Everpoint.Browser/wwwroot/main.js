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

// the Ukrainian texts are small: always loaded, so switching the language needs nothing more than a reload
let builder = dotnet.withDiagnosticTracing(false).withApplicationArgumentsFromQuery()
  .withConfig({ loadAllSatelliteResources: true });
const language = chosenLanguage();
if (language) builder = builder.withApplicationCulture(language);
const runtime = await builder.create();
const config = runtime.getConfig();
await runtime.runMain(config.mainAssemblyName, [globalThis.location.href]);
