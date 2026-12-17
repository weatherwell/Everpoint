// Talks to the catalogue on the server. Answers "status\nbody"; status 0 = no connection.
export async function send(method, path, body) {
  try {
    const response = await fetch("./api/" + path, { method, body: body || undefined, headers: body ? { "content-type": "application/json" } : {}, signal: AbortSignal.timeout(20000) });
    return response.status + "\n" + await response.text();
  } catch { return "0\n"; }
}
