import { useMemo } from "react";
import { useLocation, useSearchParams } from "react-router-dom";
import { Search } from "lucide-react";
import ArchiveItemLink from "../components/ArchiveItemLink";
import GlassPanel from "../components/GlassPanel";
import { GroupTagList } from "../components/GroupTag";
import LoadingIndicator from "../components/LoadingIndicator";
import NewsArtistPicker from "../components/NewsArtistPicker";
import SectionHeader from "../components/SectionHeader";
import useDetail from "../hooks/useDetail";
import useFilterOptions from "../hooks/useFilterOptions";
import { getNews } from "../services/api";
import { getNewsNavigation } from "../utils/newsNavigation";
import {
  readOptionalInt,
  readPositiveInt,
  updateSearchParams,
} from "../utils/searchParams";

function News() {
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const filterOptions = useFilterOptions();
  const page = readPositiveInt(searchParams, "page");
  const year = searchParams.get("year") ?? "";
  const query = searchParams.get("q") ?? "";
  const groupId = readOptionalInt(searchParams, "group");
  const filters = useMemo(
    () => ({ page, pageSize: 20, year, groupId, q: query.trim(), type: "ALL" }),
    [groupId, page, query, year],
  );
  const { data, error, loading } = useDetail(getNews, filters);

  return (
    <div>
      <SectionHeader
        title="Noticias"
        subtitle="Noticias y comunicados oficiales de Hello! Project."
      />

      <div className="search-toolbar">
        <label className="archive-search">
          <Search
            aria-hidden="true"
            className="search-glyph"
          />
          <span className="sr-only">Buscar noticias</span>
          <input
            value={query}
            onChange={(event) => {
              updateSearchParams(
                setSearchParams,
                { q: event.target.value },
                { replace: true },
              );
            }}
            placeholder="Buscar noticias"
            className="search-input"
          />
        </label>
      </div>

      <NewsArtistPicker
        groups={filterOptions.groups}
        selectedId={groupId}
        onChange={(nextGroupId) =>
          updateSearchParams(setSearchParams, { group: nextGroupId })
        }
      />

      <div className="archive-summary">
        <p className="archive-count">
          {!loading && `${data?.items?.length ?? 0} ${data?.items?.length === 1 ? "noticia" : "noticias"}`}
        </p>
        <label className="filter-label">
          Año
          <select
            value={year}
            onChange={(event) => {
              updateSearchParams(setSearchParams, {
                year: event.target.value,
              });
            }}
            className="filter-select"
          >
            <option value="">Todos los años</option>
            {(data?.availableYears ?? []).map((availableYear) => (
              <option key={availableYear} value={availableYear}>
                {availableYear}
              </option>
            ))}
          </select>
        </label>
      </div>

      <div className="story-list">
        {loading && <LoadingIndicator label="Cargando noticias…" />}

        {!loading && error && (
          <GlassPanel>
            <p className="message-error">No se pudo cargar el archivo de noticias.</p>
          </GlassPanel>
        )}

        {!loading &&
          !error &&
          data?.items.map((item) => (
            <NewsCard key={item.id} item={item} returnTo={`${location.pathname}${location.search}`} />
          ))}
      </div>

      {!loading && !error && (
        <div className="pagination">
          <button
            type="button"
            aria-label="Página anterior"
            disabled={page === 1}
            onClick={() =>
              updateSearchParams(
                setSearchParams,
                { page: page - 1 },
                { resetPage: false },
              )
            }
            className="pagination-button"
          >
            ←
          </button>
          <span className="page-number">
            Página {page}
          </span>
          <button
            type="button"
            aria-label="Página siguiente"
            disabled={!data?.hasNextPage}
            onClick={() =>
              updateSearchParams(
                setSearchParams,
                { page: page + 1 },
                { resetPage: false },
              )
            }
            className="pagination-button"
          >
            →
          </button>
        </div>
      )}
    </div>
  );
}

export function NewsCard({ item, returnTo }) {
  return (
    <ArchiveItemLink navigation={getNewsNavigation(item)} returnTo={returnTo} className="story-card">
      <div className="item-meta">
        <time>{formatDate(item.date)}</time>
        <span className="news-badge">{item.type === "NEWS" ? "Noticias" : item.type}</span>
        {item.flag && <span className="flag-badge">{item.flag === "UPDATE" ? "Actualizado" : item.flag}</span>}
      </div>
      <h2 className="story-title">{item.title}</h2>
      <GroupTagList
        labels={item.category}
        artistIds={item.artistIds}
        className="stack-sm"
        tagClassName="roomy-tag"
      />
    </ArchiveItemLink>
  );
}

function formatDate(value) {
  return new Intl.DateTimeFormat("es", {
    year: "numeric",
    month: "short",
    day: "numeric",
  }).format(new Date(value));
}

export default News;
