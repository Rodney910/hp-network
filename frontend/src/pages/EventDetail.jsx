import { useLocation, useParams } from "react-router-dom";
import DetailHtml from "../components/DetailHtml";
import { DetailError, DetailLoading, DetailPage } from "../components/DetailPage";
import { GroupTagList } from "../components/GroupTag";
import { scheduleTypeLabels } from "../config/scheduleFilters.config";
import useDetail from "../hooks/useDetail";
import { getEventDetail } from "../services/api";
import { getNewsBackLabel } from "../utils/newsNavigation";

export default function EventDetail() {
  const { id } = useParams();
  const location = useLocation();
  const { data, loading, error } = useDetail(getEventDetail, id);
  const backTo = location.state?.from ?? "/events";
  const backLabel = getNewsBackLabel(backTo, "Volver a eventos");

  if (loading) return <DetailLoading />;
  if (error || !data) {
    return (
      <DetailError
        backTo={backTo}
        backLabel={backLabel}
        message="No se pudo cargar el evento."
      />
    );
  }

  return (
    <DetailPage backTo={backTo} backLabel={backLabel} sourceUrl={data.externalUrl}>
      <header className="detail-header">
        <div className="item-meta">
          <span className="event-badge">
            {scheduleTypeLabels[data.eventType] || data.eventType || "Evento"}
          </span>
          {data.dateText && <span>{data.dateText}</span>}
        </div>
        <h1 className="detail-title">{data.title}</h1>
        <GroupTagList labels={data.category} className="stack-md" />
      </header>

      <div className="article-section">
        <DetailHtml html={data.contentHtml} />
      </div>
    </DetailPage>
  );
}
