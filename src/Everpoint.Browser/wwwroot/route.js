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
