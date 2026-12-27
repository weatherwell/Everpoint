// YouTube's own player over the app's picture. Nothing is asked from YouTube before the first load().
// What happens is told to the app by number: 0 playing, 1 paused, 2 ended, 3 blocked, 4 refused (VideoEvent).
const PLAYING = 0, PAUSED = 1, ENDED = 2, BLOCKED = 3, REFUSED = 4;
const SETTLE = 800; // after a command the player first reports what it was doing before

let tell = () => { };
let api = null;
let player = null, ready = false;
let frame = null;             // the part of the page the player shows in, the player's place inside it
let shown = false;
let wanted = false, askedAt = 0; // whether it should play, and when that was said
let speed = 1;
let jump = null;              // { to, from, at }: a seek the player hasn't made yet

export function start(callback) { tell = callback; }

function loadApi() {
  return api ??= new Promise((done, failed) => {
    window.onYouTubeIframeAPIReady = done;
    const script = document.createElement("script");
    script.src = "https://www.youtube.com/iframe_api";
    script.onerror = () => { api = null; failed(new Error("YouTube can't be reached")); };
    document.head.append(script);
  });
}

export function load(id) {
  remove();
  const mine = frame = document.createElement("div");
  frame.style.cssText = "position:fixed;overflow:hidden;visibility:hidden;z-index:5";
  const place = document.createElement("div");
  place.style.cssText = "position:absolute;overflow:hidden;border-radius:" + corner + "px";
  place.append(document.createElement("div"));
  frame.append(place);
  document.body.append(frame);
  if (last) put();
  loadApi().then(() => {
    if (frame !== mine) return; // another video meanwhile
    const now = player = new YT.Player(place.firstChild, {
      host: "https://www.youtube-nocookie.com", width: "100%", height: "100%", videoId: id,
      playerVars: { playsinline: 1, rel: 0, origin: location.origin },
      events: {
        onReady: () => { if (player !== now) return; ready = true; if (wanted && shown) begin(); },
        onStateChange: e => { if (player === now) changed(e.data); },
        onError: () => { if (player === now) tell(REFUSED); },
        onAutoplayBlocked: () => { if (player === now) tell(BLOCKED); },
      },
    });
  }).catch(() => { if (frame === mine) tell(REFUSED); });
}

export function remove() {
  try { player?.destroy(); } catch { /* it never got ready */ }
  frame?.remove();
  player = frame = jump = null;
  ready = wanted = shown = false;
}

function changed(state) {
  const fresh = performance.now() - askedAt < SETTLE;
  if (state === 1) {
    if (player.getPlaybackRate() !== speed) player.setPlaybackRate(speed);
    if (!wanted && fresh) return; // the pause is on its way
    wanted = true;
    tell(PLAYING);
  } else if (state === 2) {
    if (wanted && fresh) { // the start is on its way; if it isn't, say so later
      setTimeout(() => { if (wanted && ready && player.getPlayerState() === 2) { wanted = false; tell(PAUSED); } }, SETTLE);
      return;
    }
    wanted = false;
    tell(PAUSED);
  } else if (state === 0) {
    wanted = false;
    tell(ENDED);
  }
}

function begin() {
  player.setPlaybackRate(speed);
  if (jump && !jump.sent) {
    Object.assign(jump, { sent: true, from: player.getCurrentTime(), at: performance.now() });
    player.seekTo(jump.to, true);
  }
  player.playVideo();
}

export function play() {
  wanted = true;
  askedAt = performance.now();
  if (ready && shown) begin(); // otherwise as soon as it can: it never plays unseen
}

export function pause() {
  wanted = false;
  askedAt = performance.now();
  if (ready && ![0, 5].includes(player.getPlayerState())) player.pauseVideo();
}

export function seek(to) {
  jump = { to, sent: false, from: 0, at: performance.now() };
  // a video that hasn't been started would start by itself: it goes there when it is played
  if (!ready || ![1, 2, 3].includes(player.getPlayerState())) return;
  Object.assign(jump, { sent: true, from: player.getCurrentTime() });
  player.seekTo(to, true);
}

export function rate(value) {
  speed = value;
  if (ready) player.setPlaybackRate(value);
}

export function time() {
  if (!ready) return jump ? jump.to : 0;
  const now = player.getCurrentTime() || 0;
  if (!jump) return now;
  const passed = performance.now() - jump.at;
  const there = Math.abs(jump.to - jump.from) < 0.05 ? passed > 150 : Math.abs(now - jump.to) < Math.abs(now - jump.from);
  if (jump.sent && (there && player.getPlayerState() !== 3 || passed > 1500 && player.getPlayerState() === 1)) {
    jump = null;
    return now;
  }
  return jump.to; // until the player gets there it still tells the old time
}

/** The video's length in seconds, 0 until the player knows it. */
export function duration() { return ready ? player.getDuration() || 0 : 0; }

export function running() { return ready && !jump && player.getPlayerState() === 1; }

let last = null;
let corner = 0;

/** Rounded corners of the player (the stage's video window): the picture is cut to them. */
export function round(radius) {
  corner = radius;
  if (frame) frame.firstChild.style.borderRadius = radius + "px";
}

/** The player's rectangle and that of the page part it scrolls in. */
export function place(x, y, width, height, left, top, windowWidth, windowHeight, visible) {
  last = [x, y, width, height, left, top, windowWidth, windowHeight, visible];
  if (frame) put();
}

function put() {
  const [x, y, width, height, left, top, windowWidth, windowHeight, visible] = last;
  if (visible) {
    const fx = Math.max(x, left), fy = Math.max(y, top);
    Object.assign(frame.style, { left: fx + "px", top: fy + "px",
      width: Math.max(0, Math.min(x + width, left + windowWidth) - fx) + "px",
      height: Math.max(0, Math.min(y + height, top + windowHeight) - fy) + "px" });
    Object.assign(frame.firstChild.style, { left: x - fx + "px", top: y - fy + "px", width: width + "px", height: height + "px" });
  }
  frame.style.visibility = visible ? "visible" : "hidden";
  if (visible === shown) return;
  shown = visible;
  if (shown) { if (wanted && ready) begin(); return; }
  if (!wanted) return;
  pause(); // out of sight: it may not play on
  tell(PAUSED);
}
