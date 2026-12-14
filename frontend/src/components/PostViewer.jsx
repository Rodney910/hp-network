import ExternalLink from "./ExternalLink";
import { memo, useCallback, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { ChevronLeft, ChevronRight, Download, X } from "lucide-react";
import { groups } from "../config/groups.config";
import useDetail from "../hooks/useDetail";
import usePhotoCarousel from "../hooks/usePhotoCarousel";
import InstagramVideo from "./InstagramVideo";
import { getAmebloPost, getInstagramPost, getFeedPhotoDownloadUrl, getGalleryPhotoDownloadUrl } from "../services/api";
import AmebloMediaPreview from "./AmebloMediaPreview";
import DetailHtml from "./DetailHtml";
import GroupTag from "./GroupTag";
import LoadingIndicator from "./LoadingIndicator";
import "./post-viewer.css";

const publishedFormat = new Intl.DateTimeFormat("es", {
  timeZone: "Asia/Tokyo", dateStyle: "medium", timeStyle: "short",
});
const PostHtml = memo(DetailHtml);

function PostMetadata({ post }) {
  const group = groups.find(({ artistId }) => artistId === post.groupId);
  return (
    <header className="post-viewer-heading">
      <div className="post-viewer-meta">
        <span>{post.source || "Ameblo"}</span>
        {group && <GroupTag label={group.name} artistId={group.artistId} />}
      </div>
      <h2 lang="ja">{post.title || `Publicación de ${post.source || "Ameblo"}`}</h2>
      <div className="post-viewer-meta">
        {post.author && <strong lang="ja">{post.author}</strong>}
        {post.published && <time dateTime={post.published}>{publishedFormat.format(new Date(post.published))} JST</time>}
      </div>
    </header>
  );
}

function InstagramPhoto({ photo, alt, active }) {
  const [loaded, setLoaded] = useState(false);
  return <>
    {!loaded && <img src={photo.previewUrl} alt={alt} draggable={false} loading={active ? "eager" : "lazy"} />}
    {(active || loaded) && <img src={photo.originalUrl} alt={alt} draggable={false}
      style={loaded ? undefined : { display: "none" }} onLoad={() => setLoaded(true)} />}
  </>;
}

function PostContent({ post, reference }) {
  const matchedPhoto = post.photos.findIndex(({ originalUrl, previewUrl }) =>
    (previewUrl || originalUrl) === reference.originalUrl);
  const initialIndex = matchedPhoto >= 0 ? matchedPhoto : Math.min(reference.index ?? 0, Math.max(0, post.photos.length - 1));
  const { index, showPhoto, trackProps } = usePhotoCarousel(post.photos.length, initialIndex);
  const selected = post.photos[index];
  const instagram = post.source === "Instagram";
  const html = post.contentHtml;
  const [mediaSlots, setMediaSlots] = useState(null);

  const attachBody = useCallback((body) => {
    if (!body || !html) return;
    for (const image of body.querySelectorAll("img[data-photo-index]")) {
      image.tabIndex = 0;
      image.setAttribute("role", "button");
      image.setAttribute("aria-label", `Mostrar foto ${Number(image.dataset.photoIndex) + 1} en el visor`);
    }
    const slots = Array.from(body.querySelectorAll("[data-ameblo-media]"));
    setMediaSlots({ html, slots });
  }, [html]);

  function selectInlinePhoto(event) {
    const image = event.target.closest?.("img[data-photo-index]");
    if (!image) return;
    const photoIndex = Number(image.dataset.photoIndex);
    if (!Number.isInteger(photoIndex) || !post.photos[photoIndex]) return;
    event.preventDefault();
    showPhoto(photoIndex);
  }

  return (
    <div className="post-viewer-layout">
      {selected && (
        <div className="post-viewer-media" role="group" aria-label="Galería de la publicación">
          <div className="post-viewer-frame">
            <div className="photo-carousel-track" {...trackProps}>
              {post.photos.map((photo, position) => (
                <div className="photo-carousel-slide" key={photo.originalUrl + position} aria-hidden={position !== index}>
                  {photo.videoUrl && position === index
                    ? <InstagramVideo key={photo.videoUrl} src={photo.videoUrl} poster={photo.originalUrl} postUrl={post.url}
                        label={`Video de Instagram · ${position + 1} de ${post.photos.length}`} />
                    : photo.previewUrl && !photo.video
                    ? <InstagramPhoto photo={photo} active={position === index}
                        alt={`Foto ${position + 1} de ${post.photos.length}`} />
                    : <img src={photo.originalUrl} alt={`Foto ${position + 1} de ${post.photos.length}`}
                    draggable={false} loading={position === initialIndex ? "eager" : "lazy"} referrerPolicy="no-referrer" />}
                </div>
              ))}
            </div>
            {post.photos.length > 1 && <>
              <button className="post-viewer-arrow post-viewer-arrow--previous" type="button" aria-label="Anterior"
                disabled={index === 0} onClick={() => showPhoto(index - 1)}><ChevronLeft size={20} aria-hidden="true" /></button>
              <button className="post-viewer-arrow post-viewer-arrow--next" type="button" aria-label="Siguiente"
                disabled={index === post.photos.length - 1} onClick={() => showPhoto(index + 1)}><ChevronRight size={20} aria-hidden="true" /></button>
            </>}
          </div>
          <div className="post-viewer-photo-actions">
            <span aria-live="polite" aria-label={`Elemento ${index + 1} de ${post.photos.length}`}>{index + 1} / {post.photos.length}</span>
            {selected.video ? (
              <ExternalLink href={post.url}>Ver en Instagram ↗</ExternalLink>
            ) : <a href={instagram ? getFeedPhotoDownloadUrl(post.url, selected.index)
              : getGalleryPhotoDownloadUrl({ ...post, index: selected.index })} download>
              <Download size={17} aria-hidden="true" /> Descargar foto
            </a>}
          </div>
        </div>
      )}
      <article className="post-viewer-text" aria-label="Texto de la publicación" tabIndex={0}>
        <PostMetadata post={post} />
        {instagram ? (
          <div className="post-viewer-body post-viewer-caption" lang="ja">{post.body}</div>
        ) : <div className="post-viewer-body" ref={attachBody} lang="ja" onClick={selectInlinePhoto}
          onKeyDown={(event) => { if (event.key === "Enter" || event.key === " ") selectInlinePhoto(event); }}>
          <PostHtml html={html} />
          {mediaSlots && mediaSlots.html === html && mediaSlots.slots.map((slot, position) => createPortal(
            <AmebloMediaPreview platform={slot.dataset.amebloMedia} url={slot.dataset.url}
              player={slot.dataset.player} thumbnail={slot.dataset.thumbnail} title={slot.dataset.title} />,
            slot,
            position,
          ))}
        </div>}
      </article>
    </div>
  );
}

function PostRequest({ reference, onRetry }) {
  const { data: post, loading, error } = useDetail(
    reference.shortcode ? getInstagramPost : getAmebloPost,
    reference.shortcode || reference.blog,
    reference.entryId,
  );
  if (post) return <PostContent post={post} reference={reference} />;

  return (
    <div className="post-viewer-layout">
      {reference.originalUrl && <div className="post-viewer-media post-viewer-preview">
        <img src={reference.originalUrl} alt="Foto de la publicación" referrerPolicy="no-referrer" />
      </div>}
      <div className="post-viewer-text">
        <PostMetadata post={reference} />
        {loading && <LoadingIndicator label="Cargando publicación…" />}
        {error && <p className="post-viewer-error" role="status">
          No se pudo cargar la publicación. <button type="button" onClick={onRetry}>Reintentar</button>
        </p>}
      </div>
    </div>
  );
}

export default function PostViewer({ reference, onClose }) {
  const dialog = useRef(null);
  const [attempt, setAttempt] = useState(0);

  useLayoutEffect(() => {
    const element = dialog.current;
    element.showModal();
    return () => { if (element.open) element.close(); };
  }, []);

  return (
    <dialog className="post-viewer" ref={dialog} aria-label={`Publicación de ${reference.source || "Ameblo"}`}
      onClose={(event) => { if (!event.currentTarget.open) onClose(); }}
      onClick={(event) => { if (event.currentTarget === event.target) event.currentTarget.close(); }}>
      <div className="post-viewer-shell">
        <button className="post-viewer-close" type="button" aria-label="Cerrar publicación" autoFocus
          onClick={() => dialog.current.close()}><X size={21} aria-hidden="true" /></button>
        <PostRequest key={attempt} reference={reference} onRetry={() => setAttempt((value) => value + 1)} />
      </div>
    </dialog>
  );
}
