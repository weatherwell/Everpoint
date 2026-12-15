// The app's files in the browser: kept in localStorage (key = "everpoint:" + path in the app's folder, value = base64
// of the compressed contents),
// and exports handed to the browser as downloads.
const PREFIX = "everpoint:";

export function keys() {
  const found = [];
  for (let i = 0; i < localStorage.length; i++) {
    const key = localStorage.key(i);
    if (key?.startsWith(PREFIX)) found.push(key.slice(PREFIX.length));
  }
  return found;
}

export function read(name) { return localStorage.getItem(PREFIX + name) ?? ""; }

/** False when the browser's storage is full. */
export function write(name, base64) {
  try { localStorage.setItem(PREFIX + name, base64); return true; }
  catch { return false; }
}

export function remove(name) { localStorage.removeItem(PREFIX + name); }

/**
 * Lets the user choose a file: { name, contents }, or null when they change their mind.
 * Our own input instead of Avalonia's, which tells the browser nothing about the kind of file. An iPhone then offers
 * photos and the camera too, in a menu of its own with a round preview of the (empty) input in the middle of the page.
 * It doesn't know .gp either, so the general "some file" type goes along: no picture, hence Files opens straight away.
 */
export function pick(extension) {
  return new Promise((resolve) => {
    const input = Object.assign(document.createElement("input"), { type: "file", accept: `${extension},application/octet-stream` });
    input.style.display = "none";
    document.body.append(input); // some browsers forget an input that isn't on the page
    const done = (result) => { input.remove(); resolve(result); };
    input.addEventListener("cancel", () => done(null));
    input.addEventListener("change", async () => {
      const file = input.files[0];
      done(file ? { name: file.name, contents: new Uint8Array(await file.arrayBuffer()) } : null);
    });
    input.click();
  });
}

export function download(name, bytesView) {
  const bytes = bytesView.slice();
  const url = URL.createObjectURL(new Blob([bytes]));
  const link = Object.assign(document.createElement("a"), { href: url, download: name });
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10000);
}

export function reload() { location.reload(); }
