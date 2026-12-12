import { CalendarPlus } from "lucide-react";
import { Link, useLocation, useParams } from "react-router-dom";
import DetailHtml from "../components/DetailHtml";
import {
  DetailError,
  DetailLoading,
  DetailPage,
} from "../components/DetailPage";
import { GroupTagList } from "../components/GroupTag";
import { scheduleTypeLabels } from "../config/scheduleFilters.config";
import useDetail from "../hooks/useDetail";
import { getScheduleDetail } from "../services/api";

function ScheduleDetail() {
  const { year, id } = useParams();
  const location = useLocation();
  const { data, loading, error } = useDetail(
    getScheduleDetail,
    year,
    id,
  );
  const backTo = location.state?.from ?? "/schedules";

  if (loading) return <DetailLoading />;
  if (error || !data) {
    return (
      <DetailError
        backTo={backTo}
        backLabel="Volver a la agenda"
        message="No se pudo cargar la actividad."
      />
    );
  }

  const { item, expandedContent } = data;

  return (
    <DetailPage
      backTo={backTo}
      backLabel="Volver a la agenda"
      sourceUrl={item.url}
    >
      <header className="detail-header">
        <div className="item-meta">
          <span className="event-badge">
            {scheduleTypeLabels[item.type] ?? item.type}
          </span>
          <time>
            {formatDate(item.date)} · {formatTime(item)}
          </time>
          {item.isUpdate && <StatusBadge label="Actualizado" />}
          {item.isFanClubOnly && <StatusBadge label="FC" />}
          {item.status && <StatusBadge label={item.status} />}
        </div>

        <h1 className="detail-title">
          {item.title}
        </h1>

        {item.note && (
          <p className="event-description">
            {item.note}
          </p>
        )}

        <GroupTagList
          labels={item.artists}
          artistIds={item.artistIds}
          className="stack-md"
        />

        <CalendarActions item={item} />
      </header>

      {expandedContent?.contentHtml && (
        <section className="article-section">
          <p className="detail-kicker">
            Detalles de la actividad
          </p>
          <DetailHtml html={expandedContent.contentHtml} />
        </section>
      )}

      {item.destinationKind === "release" && item.destinationId && (
        <Link
          to={`/releases/${item.destinationId}`}
          state={{ from: `${location.pathname}${location.search}` }}
          className="event-link"
        >
          Ver el lanzamiento
        </Link>
      )}
    </DetailPage>
  );
}

function CalendarActions({ item }) {
  if (!item.googleCalendarUrl && !item.iCalendarUrl) return null;

  return (
    <div className="calendar-actions">
      {item.googleCalendarUrl && (
        <a
          href={item.googleCalendarUrl}
          target="_blank"
          rel="noopener noreferrer"
          className="calendar-action"
        >
          <CalendarPlus aria-hidden="true" className="icon-small" />
          Añadir a Google Calendar
        </a>
      )}
      {item.iCalendarUrl && (
        <a
          href={item.iCalendarUrl}
          className="calendar-action"
        >
          <CalendarPlus aria-hidden="true" className="icon-small" />
          Descargar archivo de calendario
        </a>
      )}
    </div>
  );
}

function StatusBadge({ label }) {
  return (
    <span className="flag-badge">
      {label}
    </span>
  );
}

function formatDate(value) {
  return new Intl.DateTimeFormat("es", {
    weekday: "long",
    year: "numeric",
    month: "long",
    day: "numeric",
  }).format(new Date(`${value}T00:00:00`));
}

function formatTime(item) {
  if (item.timeLabel) return item.timeLabel;
  if (item.startTime && item.endTime) {
    return `${item.startTime}–${item.endTime}`;
  }

  return item.startTime ?? item.endTime ?? "Todo el día";
}

export default ScheduleDetail;
