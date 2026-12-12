import { useMemo } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import { ArrowDownWideNarrow, Search } from "lucide-react";
import GlassPanel from "../components/GlassPanel";
import { GroupTagList } from "../components/GroupTag";
import LoadingIndicator from "../components/LoadingIndicator";
import ReleaseArtistPicker from "../components/ReleaseArtistPicker";
import SectionHeader from "../components/SectionHeader";
import useDetail from "../hooks/useDetail";
import useFilterOptions from "../hooks/useFilterOptions";
import { getReleases } from "../services/api";
import {
  parseIntList,
  readPositiveInt,
  updateSearchParams,
} from "../utils/searchParams";

const releaseGenreLabels = {
  "": "Todos los tipos",
  single: "Sencillo",
  album: "Álbum",
  ep: "EP",
  video: "Video",
  distribution: "Digital",
  photoBook: "Fotolibro",
  book: "Libro",
};

const releaseGenreAliases = {
  movie: "video",
  photographs: "photoBook",
  books: "book",
};

function Releases() {
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const filterOptions = useFilterOptions();
  const page = readPositiveInt(searchParams, "page");
  const year = searchParams.get("year") ?? "";
  const genre = searchParams.get("genre") ?? "";
  const query = searchParams.get("q") ?? "";
  const sort = searchParams.get("sort") === "2" ? 2 : 1;
  const groupParam = searchParams.get("groups") ?? "";
  const releaseNameParam = searchParams.get("names") ?? "";
  const selectedGroupIds = useMemo(
    () => parseIntList(groupParam),
    [groupParam],
  );
  const selectedReleaseNameIds = useMemo(
    () => parseIntList(releaseNameParam),
    [releaseNameParam],
  );
  const artistMode =
    searchParams.get("artistMode") === "secondary" ? "secondary" : "group";
  const filters = useMemo(() => ({
    page,
    pageSize: 100,
    year,
    genre,
    groupIds: selectedGroupIds,
    releaseNameIds: selectedReleaseNameIds,
    q: query.trim(),
    sort,
  }), [genre, page, query, selectedGroupIds, selectedReleaseNameIds, sort, year]);
  const { data, error, loading } = useDetail(getReleases, filters);

  function changeArtistMode(nextMode) {
    updateSearchParams(setSearchParams, {
      artistMode: nextMode === "secondary" ? "secondary" : null,
      groups: nextMode === "secondary" ? null : selectedGroupIds,
      names: nextMode === "group" ? null : selectedReleaseNameIds,
    });
  }

  function changeGroups(nextIds) {
    updateSearchParams(setSearchParams, {
      artistMode: null,
      groups: nextIds,
      names: null,
    });
  }

  function changeReleaseNames(nextIds) {
    updateSearchParams(setSearchParams, {
      artistMode: "secondary",
      groups: null,
      names: nextIds,
    });
  }

  function clearFilters() {
    updateSearchParams(setSearchParams, {
      artistMode: null,
      groups: null,
      names: null,
      genre: null,
      year: null,
      q: null,
      sort: null,
      new: null,
    });
  }

  const activeFilterCount =
    selectedGroupIds.length +
    selectedReleaseNameIds.length +
    (genre ? 1 : 0) +
    (year ? 1 : 0) +
    (query.trim() ? 1 : 0) +
    (sort === 2 ? 1 : 0);
  const archiveGroups = useMemo(
    () => groupReleasesByYear(data?.items ?? []),
    [data],
  );

  return (
    <div>
      <SectionHeader
        title="Lanzamientos"
        subtitle="Sencillos, álbumes, EP, videos, lanzamientos digitales, fotolibros y libros."
      />

      <div className="search-toolbar">
        <label className="archive-search">
          <Search
            aria-hidden="true"
            className="search-glyph"
          />
          <span className="sr-only">Buscar lanzamientos</span>
          <input
            value={query}
            onChange={(event) =>
              updateSearchParams(
                setSearchParams,
                { q: event.target.value },
                { replace: true },
              )
            }
            placeholder="Buscar por título o artista"
            className="search-input"
          />
        </label>
      </div>

      <ReleaseArtistPicker
        groups={filterOptions.groups}
        names={filterOptions.releaseNames}
        mode={artistMode}
        selectedGroupIds={selectedGroupIds}
        selectedNameIds={selectedReleaseNameIds}
        onModeChange={changeArtistMode}
        onGroupsChange={changeGroups}
        onNamesChange={changeReleaseNames}
      />

      <div className="archive-summary">
        <div className="option-row">
          <select
            value={genre}
            onChange={(event) =>
              updateSearchParams(setSearchParams, {
                genre: event.target.value,
              })
            }
            aria-label="Tipo de lanzamiento"
            className="filter-select"
          >
            {filterOptions.releaseGenres.map((option) => (
              <option key={option.value} value={option.value}>
                {releaseGenreLabels[option.value] ?? option.label}
              </option>
            ))}
          </select>
          <select
            value={year}
            onChange={(event) =>
              updateSearchParams(setSearchParams, {
                year: event.target.value,
              })
            }
            aria-label="Año de lanzamiento"
            className="filter-select"
          >
            <option value="">Todos los años</option>
            {(data?.availableYears ?? []).map((availableYear) => (
              <option key={availableYear} value={availableYear}>
                {availableYear}
              </option>
            ))}
          </select>
        </div>

        <div className="sort-options">
          <label className="sort-label">
            <ArrowDownWideNarrow aria-hidden="true" className="icon-small" />
            <span className="sr-only">Orden por fecha</span>
            <select
              value={sort}
              onChange={(event) =>
                updateSearchParams(setSearchParams, {
                  sort: event.target.value === "2" ? "2" : null,
                })
              }
              aria-label="Orden por fecha"
              className="sort-select"
            >
              <option value="1">Más recientes primero</option>
              <option value="2">Más antiguos primero</option>
            </select>
          </label>
          {activeFilterCount > 0 && (
            <button
              type="button"
              onClick={clearFilters}
              className="text-action"
            >
              Quitar filtros
            </button>
          )}
        </div>
      </div>

      {loading && <LoadingIndicator label="Cargando lanzamientos…" />}

      {!loading && error && (
        <div className="article-section">
          <GlassPanel>
            <p className="message-error">No se pudo cargar el catálogo de lanzamientos.</p>
          </GlassPanel>
        </div>
      )}

      {!loading && !error && page === 1 && data?.newReleases?.length > 0 && (
        <ReleaseSection
          title="Novedades"
          items={data.newReleases}
          returnTo={`${location.pathname}${location.search}`}
          featured
        />
      )}

      {!loading &&
        !error &&
        archiveGroups.map((group) => (
          <ReleaseSection
            key={group.year}
            title={group.year}
            items={group.items}
            returnTo={`${location.pathname}${location.search}`}
          />
        ))}

      {!loading &&
        !error &&
        archiveGroups.length === 0 &&
        (page !== 1 || data?.newReleases?.length === 0) && (
          <div className="article-section">
            <GlassPanel>
              <p className="message-empty">
                No hay lanzamientos que coincidan con estos filtros.
              </p>
            </GlassPanel>
          </div>
        )}

      {!loading && !error && (page > 1 || data?.hasNextPage) && (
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

function ReleaseSection({ title, items, returnTo, featured = false }) {
  return (
    <section
      className={
        featured
          ? "featured-releases"
          : "release-section"
      }
    >
      <h2 className="release-section-title">
        {title}
      </h2>
      <div className="release-grid">
        {items.map((item) => (
          <ReleaseCard key={item.id} item={item} returnTo={returnTo} />
        ))}
      </div>
    </section>
  );
}

export function ReleaseCard({ item, returnTo }) {
  const releaseTypes = new Set(
    item.types?.map((type) => releaseGenreAliases[type] ?? type),
  );
  const [releaseType] = releaseTypes;
  const releaseLabel = releaseTypes.size === 1
    ? releaseGenreLabels[releaseType] ?? item.releaseType
    : item.releaseType;

  return (
    <Link
      to={`/releases/${item.id}`}
      state={{ from: returnTo }}
      className="release-card"
    >
      <div className="cover-wrap">
        <img
          src={item.coverImageUrl}
          alt={item.title}
          className="cover-image"
          loading="lazy"
        />
      </div>
      <div className="card-body">
        <div className="card-meta">
          <time>{formatDate(item.releaseDate)}</time>
          <span className="release-badge">
            {releaseLabel}
          </span>
        </div>
        <h3 className="release-title">
          {item.title}
        </h3>
        <GroupTagList
          labels={item.category}
          artistIds={item.artistIds}
          className="stack-sm"
          tagClassName="roomy-tag"
        />
        {item.catalogNumber && (
          <p className="catalogue-number">
            {item.catalogNumber}
          </p>
        )}
      </div>
    </Link>
  );
}

function groupReleasesByYear(items) {
  const groups = new Map();

  for (const item of items) {
    const releaseYear = String(item.releaseDate).slice(0, 4);
    if (!groups.has(releaseYear)) groups.set(releaseYear, []);
    groups.get(releaseYear).push(item);
  }

  return [...groups.entries()].map(([year, groupedItems]) => ({
    year,
    items: groupedItems,
  }));
}

function formatDate(value) {
  return new Intl.DateTimeFormat("es", {
    year: "numeric",
    month: "short",
    day: "numeric",
  }).format(new Date(value));
}

export default Releases;
