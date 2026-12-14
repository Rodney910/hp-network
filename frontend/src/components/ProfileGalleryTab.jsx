import { useEffect, useMemo, useRef, useState } from "react";
import { CalendarDays, ChevronLeft, ChevronRight, Download, X } from "lucide-react";
import useDismissibleDetails from "../hooks/useDismissibleDetails";
import useDetail from "../hooks/useDetail";
import { getFeedGallery, getInstagramGallery, hasInstagramGallery, getMemberProfile, getOfficialPhotoDownloadUrl } from "../services/api";
import LoadingIndicator from "./LoadingIndicator";
import PostViewer from "./PostViewer";
import "./profile-gallery.css";

const japanMonth = new Intl.DateTimeFormat("sv-SE", { timeZone: "Asia/Tokyo", year: "numeric", month: "2-digit" });
const monthLabel = new Intl.DateTimeFormat("es", { timeZone: "UTC", year: "numeric", month: "long" });
const shortMonthLabel = new Intl.DateTimeFormat("es", { timeZone: "UTC", month: "short" });
const dayLabel = new Intl.DateTimeFormat("es", { timeZone: "UTC", month: "long", day: "numeric" });
const monthOptions = Array.from({ length: 12 }, (_, index) => ({
  key: String(index + 1).padStart(2, "0"),
  label: shortMonthLabel.format(new Date(Date.UTC(2020, index, 1))),
}));

function formatDate(date, formatter) {
  return formatter.format(new Date(`${date}T00:00:00Z`));
}

function photoKey({ blog, entryId, index, shortcode }) {
  if (shortcode) return "instagram/" + shortcode + "/" + index;
  return `${blog}/${entryId}/${index}`;
}

function MonthFilter({ month, latestMonth, onChange }) {
  const [year, setYear] = useState(() => Number(month.slice(0, 4)));
  const menu = useDismissibleDetails();
  const trigger = useRef(null);

  function close() {
    menu.current.open = false;
    trigger.current.focus({ preventScroll: true });
  }

  return (
    <details ref={menu} className="feed-filters gallery-month-filter"
      onToggle={(event) => { if (event.currentTarget.open) setYear(Number(month.slice(0, 4))); }}
      onKeyDown={(event) => { if (event.key === "Escape" && menu.current.open) close(); }}>
      <summary ref={trigger} className="recency">
        <CalendarDays className="icon" aria-hidden="true" />
        {formatDate(`${month}-01`, monthLabel)}
      </summary>
      <div className="feed-filter-menu gallery-month-menu glass">
        <div className="gallery-year">
          <button type="button" aria-label="Año anterior" onClick={() => setYear(year - 1)}>
            <ChevronLeft size={17} aria-hidden="true" />
          </button>
          <strong>{year}</strong>
          <button type="button" aria-label="Año siguiente" disabled={year >= Number(latestMonth.slice(0, 4))}
            onClick={() => setYear(year + 1)}>
            <ChevronRight size={17} aria-hidden="true" />
          </button>
        </div>
        <div className="gallery-month-options" role="group" aria-label="Mes">
          {monthOptions.map(({ key, label }) => {
            const option = `${year}-${key}`;
            return <button key={key} type="button" aria-pressed={option === month} disabled={option > latestMonth}
              onClick={() => { onChange(option); close(); }}>{label}</button>;
          })}
        </div>
      </div>
    </details>
  );
}

function PhotoViewer({ photo, onClose }) {
  const dialog = useRef(null);
  const [imageStatus, setImageStatus] = useState("loading");

  useEffect(() => {
    const element = dialog.current;
    element.showModal();
    return () => { if (element.open) element.close(); };
  }, []);

  return (
    <dialog ref={dialog} className="gallery-photo-dialog" aria-label="Foto original"
      onClose={(event) => { if (!event.currentTarget.open) onClose(); }}
      onClick={(event) => { if (event.target === event.currentTarget) event.currentTarget.close(); }}>
      <div className="gallery-photo-modal glass">
        <button type="button" className="gallery-photo-close" aria-label="Cerrar foto" autoFocus
          onClick={() => dialog.current.close()}><X size={21} aria-hidden="true" /></button>
        {imageStatus === "loading" && <LoadingIndicator label="Cargando foto original…" />}
        {imageStatus === "error" && <p role="status">No se pudo mostrar la foto original.</p>}
        <img src={photo.originalUrl} alt={photo.title || "Foto de la galería"} hidden={imageStatus !== "ready"}
          onLoad={() => setImageStatus("ready")} onError={() => setImageStatus("error")} />
        <a className="gallery-photo-download" href={photo.downloadUrl} download>
          <Download size={17} aria-hidden="true" /> Descargar foto
        </a>
      </div>
    </dialog>
  );
}

function GalleryGrid({ photos, onOpen, naturalRatio = false }) {
  return (
    <ul className={naturalRatio ? "gallery-grid gallery-grid--natural" : "gallery-grid"}>
      {photos.map((photo) => (
        <li key={photo.key ?? photoKey(photo)}>
          <button type="button" className="gallery-thumbnail glass"
            aria-label={`Abrir foto ${photo.index + 1}${photo.title ? ` de ${photo.title}` : ""}`}
            onClick={(event) => onOpen(event.currentTarget, photo)}>
            <img src={photo.thumbnailUrl ?? photo.originalUrl} width={photo.width} height={photo.height} alt="" loading="lazy" />
          </button>
        </li>
      ))}
    </ul>
  );
}

function PublicationPhotos({ source, groupId, author, month, onRestart, onOpen }) {
  const loadGallery = source === "instagram" ? getInstagramGallery : getFeedGallery;
  const [photos, setPhotos] = useState([]);
  const [cursor, setCursor] = useState(null);
  const [next, setNext] = useState(null);
  const [status, setStatus] = useState("loading");
  const [attempt, setAttempt] = useState(0);
  const marker = useRef(null);

  useEffect(() => {
    const controller = new AbortController();
    loadGallery({ groupId, author, month, after: cursor }, controller.signal)
      .then((page) => {
        if (controller.signal.aborted) return;
        setPhotos((previous) => {
          const known = new Set(previous.map(photoKey));
          return [...previous, ...page.items.filter((photo) => {
            const key = photoKey(photo);
            if (known.has(key)) return false;
            known.add(key);
            return true;
          })];
        });
        setNext(page.next === cursor ? null : page.next);
        setStatus("ready");
      })
      .catch((error) => {
        if (!controller.signal.aborted) setStatus(cursor && error.status === 400 ? "expired" : "error");
      });
    return () => controller.abort();
  }, [loadGallery, groupId, author, month, cursor, attempt]);

  useEffect(() => {
    if (status !== "ready" || !next || !marker.current) return;
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      observer.disconnect();
      setStatus("loading");
      setCursor(next);
    }, { rootMargin: "0px 0px 360px" });
    observer.observe(marker.current);
    return () => observer.disconnect();
  }, [next, status]);

  const days = useMemo(() => {
    const byDate = new Map();
    for (const photo of photos) {
      if (!byDate.has(photo.date)) byDate.set(photo.date, []);
      byDate.get(photo.date).push(photo);
    }
    return Array.from(byDate.entries()).sort(([left], [right]) => right.localeCompare(left));
  }, [photos]);

  return (
    <>
      {days.map(([date, dayPhotos]) => (
        <section className="gallery-day" key={date}>
          <h3><time dateTime={date}>{formatDate(date, dayLabel)}</time></h3>
          <GalleryGrid photos={dayPhotos} onOpen={onOpen} />
        </section>
      ))}
      {status === "loading" && <LoadingIndicator
        label={source === "instagram" ? "Cargando fotos de Instagram…" : "Cargando fotos de Ameblo…"}
        compact={photos.length > 0} />}
      {status === "ready" && next && <div ref={marker} className="gallery-load-marker" aria-hidden="true" />}
      {status === "ready" && !next && photos.length === 0 && <p className="feed-status glass">
        {source === "instagram" ? "No hay fotos de Instagram archivadas para este mes." : "No hay fotos para este mes."}
      </p>}
      {status === "error" && <div className="feed-status glass" role="status">
        No se pudieron cargar las fotos. {" "}
        <button type="button" onClick={() => { setStatus("loading"); setAttempt((value) => value + 1); }}>Reintentar</button>
      </div>}
      {status === "expired" && <div className="feed-status glass" role="status">
        La sesión de la galería venció. {" "}
        <button type="button" onClick={onRestart}>Recargar el mes</button>
      </div>}
    </>
  );
}

function OfficialPhotoGrid({ photos, name, onOpen }) {
  if (!photos?.length) return <p className="feed-status glass">No hay fotos oficiales disponibles.</p>;

  return <GalleryGrid naturalRatio onOpen={onOpen} photos={photos.map(({ url, originalUrl, width, height }, index) => ({
    key: url, originalUrl: url, downloadUrl: getOfficialPhotoDownloadUrl(originalUrl ?? url), title: name, width, height, index,
  }))} />;
}

function GroupOfficialPhotos({ groupSlug, name, photos, loading, members, membersLoading, membersError, onOpen }) {
  const [results, setResults] = useState({});

  useEffect(() => {
    if (!members?.length) return;
    const controller = new AbortController();

    async function loadMembers() {
      for (let start = 0; start < members.length; start += 4) {
        const batch = members.slice(start, start + 4);
        const settled = await Promise.allSettled(batch.map(({ slug }) =>
          getMemberProfile(groupSlug, slug, controller.signal),
        ));
        if (controller.signal.aborted) return;
        const loaded = Object.fromEntries(settled.map((result, index) => [
          batch[index].slug, result.status === "fulfilled" ? result.value.photos : null,
        ]));
        setResults((previous) => ({ ...previous, ...loaded }));
      }
    }

    loadMembers();
    return () => controller.abort();
  }, [groupSlug, members]);

  const galleries = members?.map(member => ({
    ...member,
    photos: Object.hasOwn(results, member.slug)
      ? results[member.slug]
      : getMemberProfile.peek(groupSlug, member.slug)?.photos,
  }));
  const waitingForMembers = membersLoading || galleries?.some(({ photos }) => photos === undefined);
  const hasMemberError = membersError || members?.some(({ slug }) => results[slug] === null);

  return (
    <>
      <section className="official-gallery-section">
        <h3>{name}</h3>
        {loading ? <LoadingIndicator label="Cargando fotos oficiales del grupo…" />
          : <OfficialPhotoGrid photos={photos} name={name} onOpen={onOpen} />}
      </section>
      {galleries?.map(({ slug, nameEn, nameJa, photos }) => photos?.length > 0 && (
        <section className="official-gallery-section" key={slug}>
          <h3 lang={nameEn ? undefined : "ja"}>{nameEn || nameJa}</h3>
          <OfficialPhotoGrid photos={photos} name={nameEn || nameJa} onOpen={onOpen} />
        </section>
      ))}
      {waitingForMembers && <LoadingIndicator label="Cargando fotos oficiales de integrantes…" compact />}
      {hasMemberError && <p className="feed-status glass" role="status">No se pudieron cargar todas las fotos de integrantes.</p>}
    </>
  );
}

export default function ProfileGalleryTab({ groupId, author, official }) {
  const availability = useDetail(hasInstagramGallery, author ? groupId : null, author);
  const showInstagram = !author || availability.data || availability.error;
  const latestMonth = japanMonth.format(new Date());
  const [month, setMonth] = useState(latestMonth);
  const [source, setSource] = useState("ameblo");
  const [revision, setRevision] = useState(0);
  const [selected, setSelected] = useState(null);
  const photoTrigger = useRef(null);

  function openPhoto(trigger, photo) {
    photoTrigger.current = trigger;
    setSelected(photo.shortcode ? { ...photo, originalUrl: photo.thumbnailUrl } : photo);
  }

  function closePhoto() {
    setSelected(null);
    photoTrigger.current?.focus({ preventScroll: true });
  }

  return (
    <section className="profile-gallery-tab" aria-label="Galería">
      <div className="gallery-toolbar">
        {(official || showInstagram) && <div className="gallery-sources glass" role="group" aria-label="Fuente de las fotos">
          <button type="button" aria-pressed={source === "ameblo"} onClick={() => setSource("ameblo")}>Ameblo</button>
          {showInstagram && <button type="button" aria-pressed={source === "instagram"} onClick={() => setSource("instagram")}>Instagram</button>}
          {official && <button type="button" aria-pressed={source === "official"} onClick={() => setSource("official")}>Fotos oficiales</button>}
        </div>}
        {source !== "official" && <MonthFilter month={month} latestMonth={latestMonth} onChange={setMonth} />}
      </div>
      {source === "official" && official && <GroupOfficialPhotos {...official} onOpen={openPhoto} />}
      {source !== "official" && <PublicationPhotos key={JSON.stringify([source, groupId, author, month, revision])} source={source}
        groupId={groupId} author={author} month={month} onOpen={openPhoto} onRestart={() => setRevision((value) => value + 1)} />}
      {selected && (selected.blog || selected.shortcode
        ? <PostViewer reference={selected} onClose={closePhoto} />
        : <PhotoViewer photo={selected} onClose={closePhoto} />)}
    </section>
  );
}
