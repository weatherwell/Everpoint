// Each section and each Technique topic has an address of its own (/editor, /theory, /technique/vibrato): the app
// writes it into the address bar as it goes, and Back and Forward in the browser go back to it.
export function push(path, title) {
  document.title = title;
  if (location.pathname !== path) history.pushState(null, "", path);
}

export function replace(path, title) {
  document.title = title;
  if (location.pathname !== path) history.replaceState(null, "", path + location.hash);
}

export function path() { return location.pathname; }

export function listen(changed) {
  addEventListener("popstate", () => changed(location.pathname));
}

// The stage fills the screen; where the browser can't (an iPhone), the page stays as it is.
export function fullScreen(on) {
  try {
    if (on && !document.fullscreenElement) document.documentElement.requestFullscreen?.()?.catch?.(() => {});
    else if (!on && document.fullscreenElement) document.exitFullscreen?.()?.catch?.(() => {});
  } catch { }
}

// The browser's own Esc leaves full screen without the page hearing the key: the stage is told.
export function listenFullScreen(changed) {
  document.addEventListener("fullscreenchange", () => changed(!!document.fullscreenElement));
}
