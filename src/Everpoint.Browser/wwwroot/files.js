// The app's files in the browser: kept in localStorage (key = "everpoint:" + path in the app's folder, value = base64),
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
