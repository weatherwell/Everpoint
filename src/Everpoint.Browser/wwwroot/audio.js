// Sound in the browser: the app renders the sound in C# (the same synthesis as on the desktop) and hands it here as
// 16-bit mono samples; Web Audio plays them. Named channels: "phrase" (pause, seek, loop), "metronome", "once".
let ctx = null;
const channels = new Map(); // name -> { buffer, source, startedAt, offset, loop, paused }
const RATE = 44100;

function context() {
  ctx ??= new AudioContext({ sampleRate: RATE });
  if (ctx.state === "suspended") ctx.resume();
  return ctx;
}

function toBuffer(view) {
  const pcm = new Int16Array(view.slice().buffer); // a copy: the .NET memory may move
  const c = context();
  const buffer = c.createBuffer(1, Math.max(pcm.length, 1), RATE);
  const data = buffer.getChannelData(0);
  for (let i = 0; i < pcm.length; i++) data[i] = pcm[i] / 32768;
  return buffer;
}

function startSource(ch, offset) {
  const c = context();
  ch.source?.stop();
  const source = c.createBufferSource();
  source.buffer = ch.buffer;
  source.loop = ch.loop;
  source.connect(c.destination);
  source.start(0, Math.min(offset, Math.max(ch.buffer.duration - 0.001, 0)));
  source.onended = () => { if (ch.source === source && !ch.loop) { ch.source = null; ch.ended = true; } };
  ch.source = source;
  ch.startedAt = c.currentTime - offset;
  ch.paused = false;
  ch.ended = false;
}

/** Plays samples on a channel, replacing what it played; returns the length in seconds. */
export function play(name, samplesView, loop, offsetSeconds, paused) {
  const ch = channels.get(name) ?? {};
  channels.set(name, ch);
  ch.buffer = toBuffer(samplesView);
  ch.loop = loop;
  if (paused) { ch.source?.stop(); ch.source = null; ch.offset = offsetSeconds; ch.paused = true; ch.ended = false; }
  else startSource(ch, offsetSeconds);
  return ch.buffer.duration;
}

export function position(name) {
  const ch = channels.get(name);
  if (!ch?.buffer) return -1;
  if (ch.paused) return ch.offset;
  if (!ch.source) return ch.ended ? ch.buffer.duration : -1;
  const t = context().currentTime - ch.startedAt;
  return ch.loop ? t % ch.buffer.duration : Math.min(t, ch.buffer.duration);
}

export function isPlaying(name) { const ch = channels.get(name); return !!ch?.source && !ch.paused; }
export function isPaused(name) { return !!channels.get(name)?.paused; }

export function pause(name) {
  const ch = channels.get(name);
  if (!ch?.source || ch.paused) return;
  ch.offset = position(name);
  ch.source.stop();
  ch.source = null;
  ch.paused = true;
}

export function resume(name) {
  const ch = channels.get(name);
  if (ch?.paused && ch.buffer) startSource(ch, ch.offset);
}

export function seek(name, seconds) {
  const ch = channels.get(name);
  if (!ch?.buffer) return;
  if (ch.paused) ch.offset = seconds;
  else if (ch.source) startSource(ch, seconds);
}

export function setLoop(name, loop) {
  const ch = channels.get(name);
  if (!ch) return;
  ch.loop = loop;
  if (ch.source) ch.source.loop = loop;
}

export function stop(name) {
  const ch = channels.get(name);
  if (!ch) return;
  ch.source?.stop();
  ch.source = null;
  ch.paused = false;
  ch.ended = false;
}

// for checking the page by hand: what each channel holds and plays
globalThis.everpointAudio = () => Object.fromEntries([...channels].map(([name, ch]) =>
  [name, { seconds: ch.buffer?.duration ?? 0, playing: !!ch.source && !ch.paused, paused: !!ch.paused, state: ctx?.state }]));
