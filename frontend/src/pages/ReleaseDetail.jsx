import ExternalLink from "../components/ExternalLink";
import { useLocation, useParams } from "react-router-dom";
import DetailHtml from "../components/DetailHtml";
import {
  DetailError,
  DetailLoading,
  DetailPage,
} from "../components/DetailPage";
import { GroupTagList } from "../components/GroupTag";
import useDetail from "../hooks/useDetail";
import { getReleaseDetail } from "../services/api";
import { getNewsBackLabel } from "../utils/newsNavigation";

function ReleaseDetail() {
  const { id } = useParams();
  const location = useLocation();
  const { data, loading, error } = useDetail(getReleaseDetail, id);
  const backTo = location.state?.from ?? "/releases";
  const backLabel = getNewsBackLabel(backTo, "Volver a lanzamientos");

  if (loading) return <DetailLoading />;
  if (error || !data) {
    return (
      <DetailError
        backTo={backTo}
        backLabel={backLabel}
        message="No se pudo cargar el lanzamiento."
      />
    );
  }

  return (
    <DetailPage
      backTo={backTo}
      backLabel={backLabel}
      sourceUrl={data.externalUrl}
    >
      <div className="release-detail">
        <ReleaseGallery images={data.images} title={data.title} />

        <header>
          <p className="release-kicker">
            Lanzamiento
          </p>
          <h1 className="detail-title">
            {data.title}
          </h1>
          <GroupTagList labels={data.category} className="stack-md" />

          {data.meta?.length > 0 && (
            <dl className="release-facts">
              {data.meta.map((row) => (
                <div
                  key={`${row.label}-${row.value}`}
                  className="fact-row"
                >
                  <dt className="fact-label">
                    {row.label}
                  </dt>
                  <dd className="fact-value">{row.value}</dd>
                </div>
              ))}
            </dl>
          )}
        </header>
      </div>

      <div className="release-section">
        <DetailHtml html={data.contentHtml} />
      </div>
    </DetailPage>
  );
}

function ReleaseGallery({ images = [], title }) {
  if (images.length === 0) {
    return (
      <div className="cover-placeholder">
        Portada no disponible
      </div>
    );
  }

  return (
    <div className="cover-gallery">
      {images.map((image, index) => (
        <figure
          key={`${image.fullImageUrl}-${image.caption}-${index}`}
          className="min-inline"
        >
          <ExternalLink href={image.fullImageUrl}>
            <img
              src={image.thumbnailUrl || image.fullImageUrl}
              alt={image.caption || title}
              className="gallery-image"
            />
          </ExternalLink>
          {image.caption && (
            <figcaption className="gallery-caption">
              {image.caption}
            </figcaption>
          )}
        </figure>
      ))}
    </div>
  );
}

export default ReleaseDetail;
