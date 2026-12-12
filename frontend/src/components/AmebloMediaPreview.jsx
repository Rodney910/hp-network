import { useState } from "react";
import { ArrowUpRight, Instagram, Play } from "lucide-react";

export default function AmebloMediaPreview({ platform, url, player, thumbnail, title }) {
  const [expanded, setExpanded] = useState(false);
  const [thumbnailFailed, setThumbnailFailed] = useState(false);
  const youtube = platform === "youtube";
  const service = youtube ? "YouTube" : "Instagram";
  const Icon = youtube ? Play : Instagram;

  return (
    <span className="post-media-preview" lang="es">
      {expanded ? (
        <iframe
          className={`post-media-frame post-media-frame--${platform}`}
          src={player}
          title={title || (youtube ? "Video de YouTube" : "Publicación de Instagram")}
          referrerPolicy="strict-origin-when-cross-origin"
          allow={youtube ? "autoplay; encrypted-media; picture-in-picture" : undefined}
          allowFullScreen={youtube}
        />
      ) : (
        <button className="post-media-trigger" type="button" onClick={() => setExpanded(true)}>
          {thumbnail && !thumbnailFailed && (
            <img src={thumbnail} alt="" loading="lazy" referrerPolicy="no-referrer"
              onError={() => setThumbnailFailed(true)} />
          )}
          <span className="post-media-trigger-label">
            <Icon size={17} aria-hidden="true" />
            {youtube ? "Reproducir video" : "Mostrar publicación"}
          </span>
        </button>
      )}
      <span className="post-media-caption">
        {title && <strong lang="ja">{title}</strong>}
        <a href={url} target="_blank" rel="noopener noreferrer">
          Ver en {service} <ArrowUpRight size={14} aria-hidden="true" />
        </a>
      </span>
    </span>
  );
}
