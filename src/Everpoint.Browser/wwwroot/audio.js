// Sound in the browser: the app renders the sound in C# (the same synthesis as on the desktop) and hands it here as
// mono samples; Web Audio plays them. Short sounds are played whole on named channels ("metronome", "once"); a phrase
// or a song comes piece by piece while it plays (the "song" part below).
let ctx = null;
const channels = new Map(); // name -> { buffer, source, startedAt }
const RATE = 44100;

function context() {
  ctx ??= new AudioContext({ sampleRate: RATE });
  if (ctx.state !== "running") ctx.resume().catch(() => {}); // also "interrupted": a call or the lock screen on iOS
  return ctx;
}

// a phone allows sound only from a touch itself, and the app starts a song a moment after one
for (const touch of ["pointerup", "touchend", "keydown"]) document.addEventListener(touch, () => context(), { capture: true });

// ---- Sound and picture together ----
// From the moment the app looks where the music is, a lit dot needs about this long to be on the screen: the timer, the
// drawing, the screen's own frame. The speakers have their delay too, small on a phone, long over Bluetooth.
const PICTURE = 0.065;
let speakers = null; // seconds, smoothed: browsers report it a little differently every time

function speakerDelay() {
  const c = context();
  const reported = c.outputLatency || c.baseLatency || 0;
  if (c.state !== "running" || !(reported < 1)) return speakers ?? 0;
  speakers = speakers === null || !c.outputLatency ? reported : speakers + (reported - speakers) * 0.03;
  return speakers;
}

/** When a sound started by a touch should begin, for its dot to be seen at the same moment: at once over slow speakers. */
const withPicture = () => context().currentTime + Math.max(0, PICTURE - speakerDelay());

function toBuffer(view) {
  const pcm = new Int16Array(view.slice().buffer); // a copy: the .NET memory may move
  const c = context();
  const buffer = c.createBuffer(1, Math.max(pcm.length, 1), RATE);
  const data = buffer.getChannelData(0);
  for (let i = 0; i < pcm.length; i++) data[i] = pcm[i] / 32768;
  return buffer;
}

/** Plays samples on a channel, replacing what it played; returns the length in seconds. */
export function play(name, samplesView, loop) {
  const ch = channels.get(name) ?? {};
  channels.set(name, ch);
  ch.buffer = toBuffer(samplesView);
  const c = context();
  const at = withPicture();
  ch.source?.stop(at);
  const source = c.createBufferSource();
  source.buffer = ch.buffer;
  source.loop = loop;
  source.connect(c.destination);
  source.start(at);
  source.onended = () => { if (ch.source === source) ch.source = null; };
  ch.source = source;
  ch.startedAt = at;
  return ch.buffer.duration;
}

export function stop(name) {
  const ch = channels.get(name);
  if (!ch) return;
  ch.source?.stop();
  ch.source = null;
}

// ---- The song: pieces a fraction of a second long, each scheduled right where the one before it ends ----

let song = null; // { gain, pieces: [{ buffer, from, at, source }], next, paused, at, ended }
let countInEnd = 0; // when the count-in is over, on the audio clock: the song starts exactly there
const aligned = (time) => Math.ceil(time * RATE - 1e-3) / RATE; // between two samples the joints would click

function schedule(piece, skip) {
  const c = context();
  let at = song.next;
  if (at < c.currentTime + 0.005) at = Math.max(c.currentTime + 0.03, countInEnd, song.fresh ? withPicture() : 0); // the first piece, or it came late
  song.fresh = false;
  at = aligned(at);
  const source = c.createBufferSource();
  source.buffer = piece.buffer;
  source.connect(song.gain);
  source.start(at, skip / RATE);
  piece.source = source;
  piece.at = at - skip / RATE;
  song.next = piece.at + piece.buffer.length / RATE;
}

/** The sample being played now, counted from the start of the song (a loop keeps counting). */
function songAt(now = context().currentTime) {
  if (song.paused) return song.at;
  for (let i = song.pieces.length - 1; i >= 0; i--) {
    const p = song.pieces[i];
    if (p.at <= now) return p.from + Math.min(p.buffer.length, (now - p.at) * RATE);
  }
  return song.pieces[0]?.from ?? song.at;
}

/** A new song from a sample on; what played fades out under it. Its pieces follow with songPush. */
export function songStart(from, paused) {
  songStop();
  const c = context();
  const gain = c.createGain();
  gain.connect(c.destination);
  if (from > 0) { // from the middle of ringing notes: a hard start would click
    gain.gain.setValueAtTime(0, c.currentTime);
    gain.gain.linearRampToValueAtTime(1, c.currentTime + 0.045);
  }
  song = { gain, pieces: [], next: 0, paused, at: from, ended: false, fresh: from === 0 };
}

export function songPush(samplesView, from) {
  if (!song) return;
  const data = new Float32Array(samplesView.slice().buffer); // a copy: the .NET memory may move
  const buffer = context().createBuffer(1, data.length, RATE);
  buffer.copyToChannel(data, 0);
  const piece = { buffer, from };
  song.pieces.push(piece);
  if (song.paused) return;
  schedule(piece, 0);
  const now = ctx.currentTime;
  while (song.pieces.length > 1 && song.pieces[1].at < now - 0.8) song.pieces.shift(); // played
}

/** Nothing more will come: the song is over when its last piece is. */
export function songEnd() { if (song) song.ended = true; }

/** How many seconds are ready beyond what is heard now. */
export function songAhead() {
  const last = song?.pieces.at(-1);
  return last ? Math.max(0, (last.from + last.buffer.length - songAt()) / RATE) : 0;
}

export function songPosition() { return song ? songAt() : -1; }
/** The sample that will be heard when what is drawn now is seen. */
export function songPicture() { return song ? songAt(context().currentTime + PICTURE - speakerDelay()) : -1; }
export function songIsPaused() { return !!song?.paused; }
export function songIsPlaying() { return !!song && !song.paused && !(song.ended && context().currentTime >= song.next); }

export function songPause() {
  if (!song || song.paused) return;
  song.at = songAt();
  song.paused = true;
  fade(song);
  song.pieces = song.pieces.filter(p => p.from + p.buffer.length > song.at);
}

export function songResume() {
  if (!song?.paused) return;
  song.paused = false;
  song.next = 0;
  song.gain = context().createGain();
  song.gain.connect(ctx.destination);
  song.pieces.forEach(p => schedule(p, Math.max(0, Math.round(song.at - p.from))));
}

export function songStop() {
  if (song && !song.paused) fade(song);
  song = null;
}

/** A few milliseconds to silence instead of a click. */
function fade(s) {
  const now = context().currentTime;
  s.gain.gain.cancelScheduledValues(now);
  s.gain.gain.setValueAtTime(1, now);
  s.gain.gain.linearRampToValueAtTime(0, now + 0.03);
  s.pieces.forEach(p => p.source?.stop(now + 0.04));
}

/** Plays a count-in; a paused song resumed within it starts right when it ends. Returns the seconds it takes. */
export function countIn(samplesView) {
  const seconds = play("once", samplesView, false);
  countInEnd = channels.get("once").startedAt + seconds;
  return countInEnd - context().currentTime;
}

export function countInStop() { stop("once"); countInEnd = 0; }

// back from the lock screen or another app: the clock stood still, the song carries on from where it was
document.addEventListener("visibilitychange", () => { if (!document.hidden && ctx && ctx.state !== "running") ctx.resume(); });

// for checking the page by hand: what each channel holds and plays
globalThis.everpointAudio = () => ({
  state: ctx?.state,
  speakers, reported: ctx?.outputLatency,
  song: song && { seconds: songAt() / RATE, ahead: songAhead(), playing: songIsPlaying(), paused: song.paused, pieces: song.pieces.length },
  ...Object.fromEntries([...channels].map(([name, ch]) => [name, { seconds: ch.buffer?.duration ?? 0, playing: !!ch.source }])),
});
