import InstagramVideo from "./InstagramVideo";
import { ChevronLeft, ChevronRight, Download } from "lucide-react";
import usePhotoCarousel from "../hooks/usePhotoCarousel";
import { getFeedPhotoDownloadUrl } from "../services/api";
import "./feed-photos.css";

export default function FeedPhotos({ photos, videos, postUrl, onOpen, viewerOpen }) {
  const { index, showPhoto, trackProps } = usePhotoCarousel(photos.length);
  const hasMultiple = photos.length > 1;


  return (
    <div className="feed-photos" role="group" aria-label="Galería de la publicación">
      <div className="feed-photos-frame">
        <div className="photo-carousel-track" {...trackProps}>
          {photos.map((url, position) => {
            if (videos?.[position] && position === index && !viewerOpen) {
              return <div className="photo-carousel-slide" key={position}>
                <InstagramVideo key={videos[position]} src={videos[position]} poster={url} postUrl={postUrl}
                  label={`Video de Instagram · ${position + 1} de ${photos.length}`} />
              </div>;
            }
            const label = `Foto ${position + 1} de ${photos.length}`;
            const image = <img
                src={url}
                alt={onOpen ? "" : label}
                loading="lazy"
                decoding="async"
                draggable={false}
                referrerPolicy="no-referrer"
              />;
            return <div className="photo-carousel-slide" key={position} aria-hidden={index !== position}>
              {onOpen ? <button className="feed-photo-open" type="button" tabIndex={index === position ? 0 : -1}
                aria-label={`Abrir publicación en la ${label.toLowerCase()}`}
                onClick={(event) => onOpen(position, event.currentTarget)}>{image}</button> : image}
            </div>;
          })}
        </div>
        {index > 0 && (
          <button type="button" className="feed-photos-chevron feed-photos-previous"
            aria-label="Anterior" onClick={() => showPhoto(index - 1)}>
            <ChevronLeft size={19} aria-hidden="true" />
          </button>
        )}
        {index < photos.length - 1 && (
          <button type="button" className="feed-photos-chevron feed-photos-next"
            aria-label="Siguiente" onClick={() => showPhoto(index + 1)}>
            <ChevronRight size={19} aria-hidden="true" />
          </button>
        )}
      </div>
      <div className="feed-photos-actions">
        {hasMultiple && <span aria-live="polite">{index + 1} / {photos.length}</span>}
        {videos?.[index] && onOpen ? (
          <button type="button" onClick={event => onOpen(index, event.currentTarget)}>Abrir publicación</button>
        ) : <a href={getFeedPhotoDownloadUrl(postUrl, index)}
          aria-label={hasMultiple ? `Descargar foto ${index + 1}` : "Descargar foto"}>
          <Download size={16} aria-hidden="true" /> Descargar foto
        </a>}
      </div>
    </div>
  );
}
