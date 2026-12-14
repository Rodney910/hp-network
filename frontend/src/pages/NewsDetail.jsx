import { useLocation, useParams } from "react-router-dom";
import DetailHtml from "../components/DetailHtml";
import {
  DetailError,
  DetailLoading,
  DetailPage,
} from "../components/DetailPage";
import { GroupTagList } from "../components/GroupTag";
import useDetail from "../hooks/useDetail";
import { getNewsDetail } from "../services/api";
import { getNewsBackLabel } from "../utils/newsNavigation";

function NewsDetail() {
  const { id } = useParams();
  const location = useLocation();
  const { data, loading, error } = useDetail(getNewsDetail, id);
  const backTo = location.state?.from ?? "/news";
  const backLabel = getNewsBackLabel(backTo, "Volver a noticias");

  if (loading) return <DetailLoading />;
  if (error || !data) {
    return (
      <DetailError
        backTo={backTo}
        backLabel={backLabel}
        message="No se pudo cargar la noticia."
      />
    );
  }

  return (
    <DetailPage
      backTo={backTo}
      backLabel={backLabel}
      sourceUrl={data.externalUrl}
    >
      <header className="detail-header">
        <div className="item-meta">
          <span className="news-badge">
            Noticias
          </span>
          <time>{formatDate(data.date)}</time>
        </div>

        <h1 className="detail-title">
          {data.title}
        </h1>

        <GroupTagList labels={data.category} className="stack-md" />
      </header>

      <div className="article-section">
        <DetailHtml html={data.contentHtml} />
      </div>
    </DetailPage>
  );
}

function formatDate(value) {
  return new Intl.DateTimeFormat("es", {
    year: "numeric",
    month: "long",
    day: "numeric",
  }).format(new Date(value));
}

export default NewsDetail;
