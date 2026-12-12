import { useEffect, useMemo, useState } from "react";
import { ArrowUpRight, ChevronLeft, ChevronRight, Sparkles } from "lucide-react";
import { groups } from "../config/groups.config";
import { getNews } from "../services/api";
import { getNewsNavigation } from "../utils/newsNavigation";
import ArchiveItemLink from "./ArchiveItemLink";

const slideDuration = 8000;
const emptyNews = [];
const newsFilters = (groupId) => ({ groupId, pageSize: 1, type: "NEWS" });

export default function HeroBanner({ news = emptyNews }) {
  const [latest, setLatest] = useState(() => Object.fromEntries(groups.map(({ artistId }) => [
    artistId, getNews.peek(newsFilters(artistId))?.items[0],
  ])));
  const [selectedGroup, setSelectedGroup] = useState(null);
  const [hovered, setHovered] = useState(false);
  const [focused, setFocused] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    Promise.allSettled(groups.map(({ artistId }) => getNews(newsFilters(artistId), controller.signal)))
      .then((results) => {
        if (controller.signal.aborted) return;
        setLatest((previous) => {
          const next = { ...previous };
          results.forEach((result, index) => {
            if (result.status === "fulfilled") next[groups[index].artistId] = result.value.items[0];
          });
          return next;
        });
      });
    return () => controller.abort();
  }, []);

  const slides = useMemo(() => groups.flatMap((artist) => {
    const story = latest[artist.artistId] ?? news.find((item) =>
      item.type === "NEWS" && item.artistIds?.includes(artist.artistId),
    );
    return story ? [{ artist, story }] : [];
  }), [latest, news]);

  const activeIndex = Math.max(0, slides.findIndex(({ artist }) => artist.artistId === selectedGroup));
  const { artist, story } = slides[activeIndex] ?? { artist: groups[0] };
  const navigation = story
    ? getNewsNavigation(story)
    : { type: "route", to: "/news?group=" + artist.artistId };

  useEffect(() => {
    if (slides.length < 2 || hovered || focused) return;

    const motion = window.matchMedia("(prefers-reduced-motion: reduce)");
    let timer;
    function schedule() {
      window.clearTimeout(timer);
      if (motion.matches || document.hidden) return;
      timer = window.setTimeout(() => {
        setSelectedGroup(slides[(activeIndex + 1) % slides.length].artist.artistId);
      }, slideDuration);
    }

    schedule();
    motion.addEventListener("change", schedule);
    document.addEventListener("visibilitychange", schedule);
    return () => {
      window.clearTimeout(timer);
      motion.removeEventListener("change", schedule);
      document.removeEventListener("visibilitychange", schedule);
    };
  }, [activeIndex, focused, hovered, slides]);

  function move(step) {
    const index = (activeIndex + step + slides.length) % slides.length;
    setSelectedGroup(slides[index].artist.artistId);
  }

  return (
    <section className="hero" aria-label="Últimas noticias por grupo"
      onPointerEnter={(event) => { if (event.pointerType !== "touch") setHovered(true); }}
      onPointerLeave={() => setHovered(false)}
      onFocus={() => setFocused(true)}
      onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) setFocused(false); }}>
      {(slides.length > 0 ? slides.map((slide) => slide.artist) : [artist]).map((group) => (
        <img key={group.id} className={`hero-photo${group.id === artist.id ? " hero-photo--current" : ""}`}
          src={group.img} alt="" />
      ))}
      <div className="hero-shade" />
      <ArchiveItemLink className="hero-link" navigation={navigation} returnTo="/">
        <div className="hero-copy" key={`${artist.id}/${story?.id ?? ""}`}>
          <span className="glass-tag"><Sparkles size={13} aria-hidden="true" />{story ? "Últimas noticias" : "Noticias"}</span>
          <div>
            <h2 lang={story ? "ja" : undefined}>{story?.title ?? artist.name}</h2>
            <div className="hero-meta">{artist.name} {navigation && <ArrowUpRight size={15} aria-hidden="true" />}</div>
          </div>
        </div>
      </ArchiveItemLink>
      {slides.length > 1 && (
        <div className="hero-controls">
          <button type="button" aria-label="Noticia anterior" onClick={() => move(-1)}>
            <ChevronLeft size={19} aria-hidden="true" />
          </button>
          <button type="button" aria-label="Siguiente noticia" onClick={() => move(1)}>
            <ChevronRight size={19} aria-hidden="true" />
          </button>
        </div>
      )}
    </section>
  );
}
