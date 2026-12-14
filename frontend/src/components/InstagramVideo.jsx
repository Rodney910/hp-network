import { useState } from "react";

export default function InstagramVideo({ src, poster, postUrl, label }) {
  const [failed, setFailed] = useState(false);
  if (failed) return (
    <iframe className="instagram-player" title={label} allowFullScreen
      src={postUrl.replace(/\/$/, "") + "/embed/"} referrerPolicy="strict-origin-when-cross-origin" />
  );
  return <video className="instagram-player" src={src} poster={poster} controls playsInline
    preload="none" aria-label={label} onError={() => setFailed(true)} />;
}
