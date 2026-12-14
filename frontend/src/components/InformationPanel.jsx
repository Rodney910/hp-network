import { ArrowRight, CalendarDays, Disc3, Newspaper } from "lucide-react";
import { Link } from "react-router-dom";
import { getNewsNavigation } from "../utils/newsNavigation";
import { getScheduleNavigation } from "../utils/scheduleNavigation";
import ArchiveItemLink from "./ArchiveItemLink";
import { GroupTagList } from "./GroupTag";

const sections = [
  { key: "news", label: "Noticias", archiveLabel: "Ver todas las noticias", icon: Newspaper, navigate: getNewsNavigation },
  { key: "events", label: "Eventos", archiveLabel: "Ver todos los eventos", icon: CalendarDays, navigate: getScheduleNavigation },
  { key: "releases", label: "Lanzamientos", archiveLabel: "Ver todos los lanzamientos", icon: Disc3,
    navigate: (item) => ({ type: "route", to: "/releases/" + item.id }) },
];

const shortDate = new Intl.DateTimeFormat("es", {
  day: "numeric",
  month: "short",
  year: "numeric",
  timeZone: "UTC",
});

function Item({ item, navigate }) {
  const navigation = navigate(item);
  const date = (item.releaseDate ?? item.date ?? "").slice(0, 10);
  const content = <>
    {item.coverImageUrl && <img src={item.coverImageUrl} loading="lazy" alt="" />}
    <div>{date && <time dateTime={date}>{shortDate.format(new Date(date))}</time>}<h4>{item.title}</h4>
      <GroupTagList labels={item.artists ?? item.category ?? []} artistIds={item.artistIds} limit={3} />
    </div>
  </>;
  return <ArchiveItemLink className="news-row" navigation={navigation} returnTo="/">{content}</ArchiveItemLink>;
}

export default function InformationPanel({ data }) {
  return sections.map(({ key, label, archiveLabel, icon: Icon, navigate }) => <section className="news glass" key={key}>
    <header><h3><Icon className="icon" />{label}</h3><Link to={"/" + key} aria-label={archiveLabel}>Ver todo <ArrowRight size={13} /></Link></header>
    {data.unavailable?.includes(key)
      ? <p role="status">Esta sección no está disponible por el momento.</p>
      : data[key]?.length
        ? data[key].map(item => <Item key={item.id} item={item} navigate={navigate} />)
        : <p>Aún no hay novedades en esta sección.</p>}
  </section>);
}
