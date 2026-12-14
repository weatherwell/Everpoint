// Plays what the C# synthesis rendered: a WAV file made in the browser, decoded and played by Web Audio.
window.everAudio = (() => {
  let ctx = null;
  let current = null;
  const api = {
    last: null, // what was played last (seconds, context state): handy when checking the page
    async play(wavBytes) {
      ctx ??= new AudioContext();
      if (ctx.state === "suspended") await ctx.resume();
      const buffer = await ctx.decodeAudioData(wavBytes.buffer.slice(wavBytes.byteOffset, wavBytes.byteOffset + wavBytes.byteLength));
      current?.stop();
      const source = ctx.createBufferSource();
      source.buffer = buffer;
      source.connect(ctx.destination);
      source.start();
      current = source;
      api.last = { seconds: buffer.duration, state: ctx.state };
      return buffer.duration;
    },
    stop() { current?.stop(); current = null; },
  };
  return api;
})();
