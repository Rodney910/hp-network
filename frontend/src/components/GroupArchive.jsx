import { ArrowUpRight } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import useDetail from "../hooks/useDetail";
import { NewsCard } from "../pages/News";
import { ReleaseCard } from "../pages/Releases";
import { getEvents, getNews, getReleases, getSchedules } from "../services/api";
import { groupScheduleItems, ScheduleList } from "./ScheduleBoard";
import LoadingIndicator from "./LoadingIndicator";

const japanDate = new Intl.DateTimeFormat("sv-SE", { timeZone: "Asia/Tokyo" });
const groupReleaseLimit = 4;

function upcomingRange(days) {
  const from = japanDate.format(new Date());
  const end = new Date(`${from}T00:00:00Z`);
  end.setUTCDate(end.getUTCDate() + days - 1);
  return { from, to: end.toISOString().slice(0, 10) };
}

function groupArchive(label, request, filtersFor) {
  const load = (id, signal) => request(filtersFor(id), signal);
  load.peek = (id) => request.peek(filtersFor(id));
  return { label, load };
}

function groupReleases(data) {
  const releases = new Map();
  for (const release of [...(data?.newReleases ?? []), ...(data?.items ?? [])]) {
    if (!releases.has(release.id)) releases.set(release.id, release);
    if (releases.size === groupReleaseLimit) break;
  }
  return [...releases.values()];
}

const archives = {
  news: groupArchive("noticias", getNews, (id) => ({ groupId: id, pageSize: 6 })),
  events: groupArchive("eventos", getEvents, (id) => ({ groupIds: [id], ...upcomingRange(90) })),
  schedules: groupArchive("agenda", getSchedules, (id) => ({ groupIds: [id], ...upcomingRange(7) })),
  releases: groupArchive("lanzamientos", getReleases, (id) => ({ groupIds: [id], pageSize: groupReleaseLimit })),
};

export default function GroupArchive({ section, artistId }) {
  const { pathname, search } = useLocation();
  const archive = archives[section];
  const { data, loading, error } = useDetail(archive.load, artistId);
  const items = section === "releases" ? groupReleases(data) : (data?.items ?? []);
  const returnTo = pathname + search;
  const archiveQuery = new URLSearchParams({
    [section === "news" ? "group" : "groups"]: artistId,
  });

  return (
    <div className="group-archive">
      {loading && <LoadingIndicator label={`Cargando ${section === "schedules" ? "la agenda" : archive.label}…`} />}
      {error && <p className="feed-status glass" role="status">No se pudieron cargar los datos.</p>}
      {!loading && !error && items.length === 0 && (
        <p className="feed-status glass">{section === "schedules" ? "No hay actividades en la agenda." : `No hay ${archive.label} para mostrar.`}</p>
      )}
      {items.length > 0 && section === "news" && (
        <div className="story-list">
          {items.map((item) => <NewsCard key={item.id} item={item} returnTo={returnTo} />)}
        </div>
      )}
      {items.length > 0 && section === "releases" && (
        <div className="release-grid">
          {items.map((item) => <ReleaseCard key={item.id} item={item} returnTo={returnTo} />)}
        </div>
      )}
      {items.length > 0 && (section === "events" || section === "schedules") && (
        <ScheduleList
          dateGroups={groupScheduleItems(section === "events" ? items.slice(0, 6) : items)}
          returnTo={returnTo}
        />
      )}
      <Link className="group-archive-link" to={`/${section}?${archiveQuery}`}>
        {section === "schedules" ? "Ver toda la agenda" : `Ver todo en ${archive.label}`} <ArrowUpRight size={15} aria-hidden="true" />
      </Link>
    </div>
  );
}
