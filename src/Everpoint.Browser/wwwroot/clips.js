// Our own short videos in the guide (with sound), each in the page's own player, laid over the app's picture exactly
// where the app shows the clip's first frame (ClipView), cut to the part of the page it scrolls in.
const clips = new Map(); // id → { frame, video }

export function place(id, src, x, y, width, height, left, top, windowWidth, windowHeight, visible) {
  let clip = clips.get(id);
  if (!clip) {
    if (!visible) return; // nothing to load before it is seen
    const frame = document.createElement("div");
    frame.style.cssText = "position:fixed;overflow:hidden;z-index:5";
    const video = document.createElement("video");
    Object.assign(video, { src, poster: src.replace(/\.mp4$/, ".jpg"), controls: true, playsInline: true, preload: "metadata" });
    video.setAttribute("controlsList", "nodownload noplaybackrate");
    video.disablePictureInPicture = true;
    video.style.cssText = "position:absolute;display:block;object-fit:cover;border-radius:14px;background:#000";
    frame.append(video);
    document.body.append(frame);
    clips.set(id, clip = { frame, video });
  }
  const { frame, video } = clip;
  if (visible) {
    const fx = Math.max(x, left), fy = Math.max(y, top);
    Object.assign(frame.style, { left: fx + "px", top: fy + "px",
      width: Math.max(0, Math.min(x + width, left + windowWidth) - fx) + "px",
      height: Math.max(0, Math.min(y + height, top + windowHeight) - fy) + "px" });
    Object.assign(video.style, { left: x - fx + "px", top: y - fy + "px", width: width + "px", height: height + "px" });
  } else if (!video.paused) {
    video.pause(); // out of sight: it may not play on
  }
  frame.style.visibility = visible ? "visible" : "hidden";
}

export function remove(id) {
  const clip = clips.get(id);
  if (!clip) return;
  clip.video.pause();
  clip.video.removeAttribute("src");
  clip.video.load(); // lets go of the file
  clip.frame.remove();
  clips.delete(id);
}
