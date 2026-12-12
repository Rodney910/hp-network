import { ChevronRight, ExternalLink, Search } from "lucide-react";
import { useMemo, useState } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import useDetail from "../hooks/useDetail";
import useFilterOptions from "../hooks/useFilterOptions";
import { getEvents, getSchedules } from "../services/api";
import {
  parseIntList,
  parseStringList,
  updateSearchParams,
} from "../utils/searchParams";
import { getScheduleNavigation } from "../utils/scheduleNavigation";
import GlassPanel from "./GlassPanel";
import LoadingIndicator from "./LoadingIndicator";
import { GroupTagList } from "./GroupTag";
import {
  ScheduleCalendar,
  ScheduleCategoryFilter,
  ScheduleFilterButton,
  ScheduleFilterDialog,
} from "./ScheduleFilterControls";
import { getScheduleCategorySections, scheduleTypeLabels } from "../config/scheduleFilters.config";
import SectionHeader from "./SectionHeader";

const EVENT_TYPES = ["CONCERT", "EVENT", "STAGE", "STREAM"];
const ALL_TYPES = [
  "RELEASE",
  ...EVENT_TYPES,
  "TV",
  "RADIO",
  "MAGAZINE",
  "WEB",
  "BIRTHDAY",
  "ANNIVERSARY",
  "OTHER",
  "TICKET",
];

const typeColors = {
  CONCERT: "type-violet",
  EVENT: "type-emerald",
  STAGE: "type-fuchsia",
  STREAM: "type-sky",
  RELEASE: "type-rose",
  TV: "type-amber",
  RADIO: "type-orange",
  MAGAZINE: "type-lime",
  WEB: "type-cyan",
  BIRTHDAY: "type-pink",
  ANNIVERSARY: "type-pink",
  TICKET: "type-indigo",
  OTHER: "type-slate",
};

function ScheduleBoard({ eventOnly = false }) {
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const [filterDialogOpen, setFilterDialogOpen] = useState(false);
  const filterOptions = useFilterOptions();
  const monthParam = searchParams.get("month") ?? "";
  const groupParam = searchParams.get("groups") ?? "";
  const memberParam = searchParams.get("members") ?? "";
  const typesParam = searchParams.get("types") ?? "";
  const month = useMemo(() => parseMonthParam(monthParam), [monthParam]);
  const selectedDate = parseDateParam(searchParams.get("day"), month);
  const selectedGroupIds = useMemo(
    () => parseIntList(groupParam),
    [groupParam],
  );
  const selectedMemberIds = useMemo(
    () => parseIntList(memberParam),
    [memberParam],
  );
  const selectedTypes = useMemo(() => {
    const allowedTypes = eventOnly ? EVENT_TYPES : ALL_TYPES;
    const requestedTypes = parseStringList(typesParam)
      .map((value) => value.toUpperCase())
      .filter((value) => allowedTypes.includes(value));

    return eventOnly && requestedTypes.length === 0
      ? EVENT_TYPES
      : requestedTypes;
  }, [eventOnly, typesParam]);
  const artistMode =
    searchParams.get("artistMode") === "secondary" ? "secondary" : "group";
  const fanClubOnly = searchParams.get("fc") === "1";
  const query = searchParams.get("q") ?? "";
  const typesKey = selectedTypes.join(",");
  const range = useMemo(
    () =>
      selectedDate
        ? { from: selectedDate, to: selectedDate }
        : getMonthRange(month),
    [month, selectedDate],
  );
  const filters = useMemo(() => ({
    ...range,
    types: typesKey,
    groupIds: selectedGroupIds,
    memberIds: selectedMemberIds,
    fanClubOnly,
    q: query.trim(),
  }), [fanClubOnly, query, range, selectedGroupIds, selectedMemberIds, typesKey]);
  const { data, error, loading } = useDetail(eventOnly ? getEvents : getSchedules, filters);

  const dateGroups = useMemo(() => groupScheduleItems(data?.items), [data]);

  const typeFilterIsDefault = eventOnly
    ? sameValues(selectedTypes, EVENT_TYPES)
    : selectedTypes.length === 0;
  const activeFilterCount =
    selectedGroupIds.length +
    selectedMemberIds.length +
    (typeFilterIsDefault ? 0 : 1) +
    (fanClubOnly ? 1 : 0) +
    (query.trim() ? 1 : 0);
  const categorySections = getScheduleCategorySections(eventOnly);

  function setTypes(nextTypes) {
    const normalizedTypes = [...new Set(nextTypes)].filter((type) =>
      (eventOnly ? EVENT_TYPES : ALL_TYPES).includes(type),
    );
    const isDefault = eventOnly
      ? sameValues(normalizedTypes, EVENT_TYPES)
      : normalizedTypes.length === 0;

    updateSearchParams(setSearchParams, {
      types: isDefault ? null : normalizedTypes,
    });
  }

  function toggleType(type) {
    if (typeFilterIsDefault) {
      setTypes([type]);
      return;
    }

    const next = selectedTypes.includes(type)
      ? selectedTypes.filter((value) => value !== type)
      : [...selectedTypes, type];
    setTypes(next);
  }

  function selectAllTypes() {
    setTypes(eventOnly ? EVENT_TYPES : []);
  }

  function changeArtistMode(nextMode) {
    updateSearchParams(setSearchParams, {
      artistMode: nextMode === "secondary" ? "secondary" : null,
      groups: nextMode === "secondary" ? null : selectedGroupIds,
      members: nextMode === "group" ? null : selectedMemberIds,
    });
  }

  function changeGroups(nextIds) {
    updateSearchParams(setSearchParams, {
      artistMode: null,
      groups: nextIds,
      members: null,
    });
  }

  function changeMembers(nextIds) {
    updateSearchParams(setSearchParams, {
      artistMode: "secondary",
      groups: null,
      members: nextIds,
    });
  }

  function clearFilters() {
    updateSearchParams(setSearchParams, {
      artistMode: null,
      groups: null,
      members: null,
      types: null,
      fc: null,
      q: null,
    });
  }

  function changeMonth(amount) {
    updateSearchParams(
      setSearchParams,
      {
        month: formatMonthParam(moveMonth(month, amount)),
        day: null,
      },
      { resetPage: false },
    );
  }

  return (
    <div className="archive-view">
      <SectionHeader
        title={eventOnly ? "Eventos" : "Agenda"}
        subtitle={
          eventOnly
            ? "Conciertos, eventos, obras y transmisiones de Hello! Project."
            : "Consulta las actividades de Hello! Project en el calendario."
        }
      />

      <div className="schedule-layout">
        <aside className="schedule-sidebar">
          <ScheduleCalendar
            month={month}
            selectedDate={selectedDate}
            onPrevious={() => changeMonth(-1)}
            onNext={() => changeMonth(1)}
            onSelectDate={(day) =>
              updateSearchParams(
                setSearchParams,
                { day: day || null },
                { resetPage: false },
              )
            }
          />

          <section className="search-panel">
            <label className="search-label">
              <Search
                aria-hidden="true"
                className="search-glyph"
              />
              <span className="sr-only">Buscar en la agenda</span>
              <input
                value={query}
                onChange={(event) =>
                  updateSearchParams(
                    setSearchParams,
                    { q: event.target.value },
                    { replace: true },
                  )
                }
                placeholder="Buscar en la agenda"
                className="search-input"
              />
            </label>

            <div className="stack-sm">
              <ScheduleFilterButton
                count={activeFilterCount}
                onClick={() => setFilterDialogOpen(true)}
              />
            </div>

            <label className="fc-toggle">
              <input
                type="checkbox"
                checked={fanClubOnly}
                onChange={(event) =>
                  updateSearchParams(setSearchParams, {
                    fc: event.target.checked ? "1" : null,
                  })
                }
                className="check-input"
              />
              Solo para el FanClub
            </label>
          </section>

          <div className="wide-only">
            <ScheduleCategoryFilter
              sections={categorySections}
              selectedTypes={selectedTypes}
              allActive={typeFilterIsDefault}
              onSelectAll={selectAllTypes}
              onToggleType={toggleType}
            />
          </div>
        </aside>

        <div className="schedule-results">
          <div className="archive-toolbar">
            <div>
              <p className="archive-count">
                {selectedDate ? "Día seleccionado" : "Vista mensual"}
              </p>
              <p className="archive-range">
                {selectedDate
                  ? formatLongDate(selectedDate)
                  : new Intl.DateTimeFormat("es", {
                      month: "long",
                      year: "numeric",
                    }).format(month)}
              </p>
            </div>
            <p className="muted-note">
              {!loading && `${data?.items?.length ?? 0} ${data?.items?.length === 1 ? "actividad" : "actividades"}`}
            </p>
          </div>

          {loading && <LoadingIndicator label={eventOnly ? "Cargando eventos…" : "Cargando agenda…"} />}

          {!loading && error && (
            <GlassPanel>
              <p className="message-error">No se pudo cargar la agenda. Inténtalo de nuevo.</p>
            </GlassPanel>
          )}

          {!loading && !error && dateGroups.length === 0 && (
            <GlassPanel>
              <p className="message-empty">
                No hay actividades que coincidan con estos filtros.
              </p>
            </GlassPanel>
          )}

          {!loading && !error && dateGroups.length > 0 && (
            <ScheduleList dateGroups={dateGroups} returnTo={`${location.pathname}${location.search}`} />
          )}
        </div>
      </div>

      <ScheduleFilterDialog
        open={filterDialogOpen}
        eventOnly={eventOnly}
        groups={filterOptions.groups}
        members={filterOptions.members}
        mode={artistMode}
        selectedGroupIds={selectedGroupIds}
        selectedMemberIds={selectedMemberIds}
        selectedTypes={selectedTypes}
        allTypesActive={typeFilterIsDefault}
        fanClubOnly={fanClubOnly}
        query={query}
        activeFilterCount={activeFilterCount}
        onClose={() => setFilterDialogOpen(false)}
        onModeChange={changeArtistMode}
        onGroupsChange={changeGroups}
        onMembersChange={changeMembers}
        onToggleType={toggleType}
        onSelectAllTypes={selectAllTypes}
        onFanClubChange={(checked) =>
          updateSearchParams(setSearchParams, { fc: checked ? "1" : null })
        }
        onQueryChange={(value) =>
          updateSearchParams(
            setSearchParams,
            { q: value },
            { replace: true },
          )
        }
        onClear={clearFilters}
      />
    </div>
  );
}

export function groupScheduleItems(items = []) {
  const groupedItems = new Map();
  for (const item of items) {
    if (!groupedItems.has(item.date)) groupedItems.set(item.date, []);
    groupedItems.get(item.date).push(item);
  }
  return [...groupedItems.entries()];
}

export function ScheduleList({ dateGroups, returnTo }) {
  return (
    <div className="schedule-list">
      {dateGroups.map(([date, items]) => (
        <section key={date} id={`schedule-day-${date}`} className="day-group">
          <DateBadge date={date} />
          <div className="day-items">
            {items.map((item) => <ScheduleItem key={item.id} item={item} returnTo={returnTo} />)}
          </div>
        </section>
      ))}
    </div>
  );
}

function DateBadge({ date }) {
  const value = parseIsoDate(date);
  return (
    <div className="date-label">
      <div className="date-tile">
        <span className="day-number">
          {value.getDate()}
        </span>
        <span className="date-month">
          {new Intl.DateTimeFormat("es", { month: "short" }).format(value)}
        </span>
      </div>
      <p className="date-weekday">
        {new Intl.DateTimeFormat("es", { weekday: "short" }).format(value)}
      </p>
    </div>
  );
}

function ScheduleItem({ item, returnTo }) {
  const navigation = getScheduleNavigation(item);
  const className = navigation
    ? "schedule-item"
    : "schedule-item";
  const content = (
    <div className="item-content">
      <div className="item-copy">
        <div className="item-meta">
          <span
            className={` type-badge ${
              typeColors[item.type] ?? typeColors.OTHER
            }`}
          >
            {scheduleTypeLabels[item.type] ?? item.type}
          </span>
          <span className="item-time">
            {formatTime(item)}
          </span>
          {item.isUpdate && <StatusBadge label="Actualizado" />}
          {item.isFanClubOnly && <StatusBadge label="FC" />}
          {item.status && <StatusBadge label={item.status} />}
        </div>

        <h2 className="item-title">
          {item.title}
        </h2>
        {item.note && (
          <p className="item-description">
            {item.note}
          </p>
        )}
        <GroupTagList
          labels={item.artists}
          artistIds={item.artistIds}
          className="item-tags"
          tagClassName="roomy-tag"
        />
      </div>

      {navigation?.type === "external" ? (
        <ExternalLink
          aria-hidden="true"
          className="item-arrow"
        />
      ) : navigation ? (
        <ChevronRight
          aria-hidden="true"
          className="item-arrow"
        />
      ) : null}
    </div>
  );

  if (!navigation) {
    return <div className={className}>{content}</div>;
  }

  if (navigation.type === "external") {
    return (
      <a
        href={navigation.href}
        target={navigation.opensInNewTab ? "_blank" : undefined}
        rel={navigation.opensInNewTab ? "noopener noreferrer" : undefined}
        className={className}
      >
        {content}
      </a>
    );
  }

  return (
    <Link
      to={navigation.to}
      state={{ from: returnTo }}
      className={className}
    >
      {content}
    </Link>
  );
}

function StatusBadge({ label }) {
  return (
    <span className="flag-badge">
      {label}
    </span>
  );
}

function parseMonthParam(value) {
  const match = /^(\d{4})-(\d{2})$/.exec(value);
  if (!match) return getCurrentMonth();

  const year = Number(match[1]);
  const month = Number(match[2]);
  if (month < 1 || month > 12) return getCurrentMonth();

  return new Date(year, month - 1, 1);
}

function getCurrentMonth() {
  const today = new Date();
  return new Date(today.getFullYear(), today.getMonth(), 1);
}

function parseDateParam(value, month) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value ?? "")) return "";
  const date = parseIsoDate(value);
  if (
    Number.isNaN(date.getTime()) ||
    date.getFullYear() !== month.getFullYear() ||
    date.getMonth() !== month.getMonth()
  ) {
    return "";
  }
  return value;
}

function formatMonthParam(date) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}`;
}

function sameValues(left, right) {
  return (
    left.length === right.length &&
    left.every((value) => right.includes(value))
  );
}

function getMonthRange(date) {
  const from = new Date(date.getFullYear(), date.getMonth(), 1);
  const to = new Date(date.getFullYear(), date.getMonth() + 1, 0);
  return { from: toIsoDate(from), to: toIsoDate(to) };
}

function moveMonth(date, amount) {
  return new Date(date.getFullYear(), date.getMonth() + amount, 1);
}

function toIsoDate(date) {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

function parseIsoDate(value) {
  return new Date(`${value}T00:00:00`);
}

function formatLongDate(value) {
  return new Intl.DateTimeFormat("es", {
    weekday: "long",
    month: "long",
    day: "numeric",
    year: "numeric",
  }).format(parseIsoDate(value));
}

function formatTime(item) {
  if (item.timeLabel) return item.timeLabel;
  if (item.startTime && item.endTime) return `${item.startTime}–${item.endTime}`;
  return item.startTime ?? item.endTime ?? "Todo el día";
}

export default ScheduleBoard;
