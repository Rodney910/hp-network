import {
  Check,
  ChevronLeft,
  ChevronRight,
  Search,
  SlidersHorizontal,
  X,
} from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { createPortal } from "react-dom";
import { getScheduleCategorySections, scheduleTypeLabels } from "../config/scheduleFilters.config";

export function ScheduleCalendar({
  today,
  month,
  selectedDate,
  onPrevious,
  onNext,
  onSelectDate,
}) {
  const cells = useMemo(() => buildMonthCells(month), [month]);

  return (
    <section className="calendar-panel">
      <div className="calendar-heading">
        <button
          type="button"
          onClick={onPrevious}
          className="schedule-calendar-nav"
          aria-label="Mes anterior"
        >
          <ChevronLeft aria-hidden="true" className="icon-small" />
        </button>
        <h2 className="calendar-caption">
          <span className="calendar-month">
            {month.getMonth() + 1}
          </span>
          <span className="calendar-year">
            {new Intl.DateTimeFormat("es", {
              month: "long",
              year: "numeric",
            }).format(month)}
          </span>
        </h2>
        <button
          type="button"
          onClick={onNext}
          className="schedule-calendar-nav"
          aria-label="Mes siguiente"
        >
          <ChevronRight aria-hidden="true" className="icon-small" />
        </button>
      </div>

      <div className="calendar-week">
        {['dom.', 'lun.', 'mar.', 'mié.', 'jue.', 'vie.', 'sáb.'].map((day) => (
          <span key={day}>{day}</span>
        ))}
      </div>

      <div className="calendar-days">
        {cells.map((cell, index) => {
          if (!cell) return <span key={`empty-${index}`} className="calendar-blank" />;

          const isoDate = toIsoDate(cell);
          const selected = selectedDate === isoDate;
          const isToday = today === isoDate;

          return (
            <button
              type="button"
              key={isoDate}
              onClick={() => onSelectDate(selected ? "" : isoDate)}
              aria-pressed={selected}
              aria-current={isToday ? "date" : undefined}
              className={` calendar-day ${
                selected
                  ? "day-selected"
                  : isToday
                    ? "day-today"
                    : "day-available"
              }`}
            >
              {cell.getDate()}
            </button>
          );
        })}
      </div>

      {selectedDate && (
        <button
          type="button"
          onClick={() => onSelectDate("")}
          className="calendar-reset"
        >
          Ver el mes completo
        </button>
      )}
    </section>
  );
}

export function ScheduleCategoryFilter({
  sections,
  selectedTypes,
  allActive,
  onSelectAll,
  onToggleType,
  compact = false,
}) {
  return (
    <section
      className={
        compact
          ? ""
          : "filter-panel"
      }
    >
      <div className="filter-heading-row">
        <h3 className="filter-heading-text">
          Categoría
        </h3>
        <CategoryChip label="Todas" active={allActive} onClick={onSelectAll} />
      </div>

      <div className="category-groups">
        {sections.map((section) => (
          <div key={section.label}>
            <div className="category-title-row">
              <p className="category-title">
                {section.label}
              </p>
              <span className="hairline" />
            </div>
            <div className="option-row">
              {section.types.map((type) => (
                <CategoryChip
                  key={type}
                  label={scheduleTypeLabels[type] ?? type}
                  active={!allActive && selectedTypes.includes(type)}
                  onClick={() => onToggleType(type)}
                />
              ))}
            </div>
          </div>
        ))}
      </div>
    </section>
  );
}

export function ScheduleFilterButton({ count, onClick }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="filter-open"
    >
      <SlidersHorizontal aria-hidden="true" className="icon-small" />
      Filtros
      <span className="muted-note">({count})</span>
    </button>
  );
}

export function ScheduleFilterDialog({
  open,
  eventOnly,
  groups,
  members,
  mode,
  selectedGroupIds,
  selectedMemberIds,
  selectedTypes,
  allTypesActive,
  fanClubOnly,
  query,
  activeFilterCount,
  onClose,
  onModeChange,
  onGroupsChange,
  onMembersChange,
  onToggleType,
  onSelectAllTypes,
  onFanClubChange,
  onQueryChange,
  onClear,
}) {
  const [optionSearch, setOptionSearch] = useState("");
  const groupMode = mode === "group";
  const sourceOptions = groupMode ? groups : members;
  const selectedIds = groupMode ? selectedGroupIds : selectedMemberIds;
  const sections = getScheduleCategorySections(eventOnly);
  const visibleOptions = useMemo(() => {
    const normalizedSearch = normalize(optionSearch);
    if (!normalizedSearch) return sourceOptions;
    return sourceOptions.filter(
      (option) =>
        normalize(option.name).includes(normalizedSearch) ||
        normalize(option.secondaryName).includes(normalizedSearch),
    );
  }, [optionSearch, sourceOptions]);

  useEffect(() => {
    if (!open) return undefined;

    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    const closeOnEscape = (event) => {
      if (event.key === "Escape") onClose();
    };
    window.addEventListener("keydown", closeOnEscape);

    return () => {
      document.body.style.overflow = previousOverflow;
      window.removeEventListener("keydown", closeOnEscape);
    };
  }, [onClose, open]);

  if (!open) return null;

  function toggleArtist(id) {
    const next = selectedIds.includes(id)
      ? selectedIds.filter((value) => value !== id)
      : [...selectedIds, id];
    if (groupMode) onGroupsChange(next);
    else onMembersChange(next);
  }

  function changeMode(nextMode) {
    setOptionSearch("");
    onModeChange(nextMode);
  }

  return createPortal(
    <div
      className="dialog-overlay"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) onClose();
      }}
    >
      <section
        role="dialog"
        aria-modal="true"
        aria-label="Filtros de la agenda"
        className="filter-dialog"
      >
        <div className="dialog-heading">
          <div>
            <p className="dialog-title">
              Filtrar agenda
            </p>
            <p className="dialog-subtitle">
              {activeFilterCount === 0
                ? "Sin filtros"
                : `${activeFilterCount} ${activeFilterCount === 1 ? "filtro activo" : "filtros activos"}`}
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="icon-button"
            aria-label="Cerrar filtros"
          >
            <X aria-hidden="true" className="icon-medium" />
          </button>
        </div>

        <div className="dialog-body">
          <div className="filter-tabs">
            <DialogTab
              label="Grupos"
              active={groupMode}
              onClick={() => changeMode("group")}
            />
            <DialogTab
              label="Integrantes"
              active={!groupMode}
              disabled={members.length === 0}
              onClick={() => changeMode("secondary")}
            />
          </div>

          <div className="filter-summary">
            <p className="muted-note">
              {selectedIds.length === 0
                ? groupMode
                  ? "Todos los grupos"
                  : "Todas las integrantes"
                : `${selectedIds.length} en la selección`}
            </p>
            {selectedIds.length > 0 && (
              <button
                type="button"
                onClick={() =>
                  groupMode ? onGroupsChange([]) : onMembersChange([])
                }
                className="text-action"
              >
                Quitar selección
              </button>
            )}
          </div>

          <label className="dialog-search">
            <Search
              aria-hidden="true"
              className="search-glyph"
            />
            <span className="sr-only">
              Buscar {groupMode ? "grupos" : "integrantes"}
            </span>
            <input
              value={optionSearch}
              onChange={(event) => setOptionSearch(event.target.value)}
              placeholder={`Buscar ${groupMode ? "grupos" : "integrantes"}`}
              className="search-input"
            />
          </label>

          <div className="artist-options">
            {visibleOptions.map((option) => (
              <ArtistOption
                key={option.id}
                label={option.name}
                secondaryLabel={groupMode ? "" : option.secondaryName}
                active={selectedIds.includes(option.id)}
                onClick={() => toggleArtist(option.id)}
              />
            ))}
          </div>

          <div className="divider" />

          <ScheduleCategoryFilter
            sections={sections}
            selectedTypes={selectedTypes}
            allActive={allTypesActive}
            onSelectAll={onSelectAllTypes}
            onToggleType={onToggleType}
            compact
          />

          <div className="divider" />

          <div className="dialog-controls">
            <label className="search-label">
              <Search
                aria-hidden="true"
                className="search-glyph"
              />
              <span className="sr-only">Buscar por título o lugar</span>
              <input
                value={query}
                onChange={(event) => onQueryChange(event.target.value)}
                placeholder="Buscar por título o lugar"
                className="search-input"
              />
            </label>
            <label className="fc-toggle">
              <input
                type="checkbox"
                checked={fanClubOnly}
                onChange={(event) => onFanClubChange(event.target.checked)}
                className="check-input"
              />
              Solo para el FanClub
            </label>
          </div>
        </div>

        <div className="dialog-footer">
          <button
            type="button"
            onClick={onClear}
            disabled={activeFilterCount === 0}
            className="secondary-action"
          >
            Quitar todos los filtros
          </button>
          <button
            type="button"
            onClick={onClose}
            className="primary-action"
          >
            <X aria-hidden="true" className="icon-small" />
            Cerrar
          </button>
        </div>
      </section>
    </div>,
    document.body,
  );
}

function CategoryChip({ label, active, onClick }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={` filter-pill ${
        active
          ? "is-selected"
          : "is-available"
      }`}
    >
      {label}
    </button>
  );
}

function DialogTab({ label, active, disabled = false, onClick }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      className={` filter-tab ${
        active
          ? "tab-selected"
          : "tab-idle"
      }`}
    >
      {label}
    </button>
  );
}

function ArtistOption({ label, secondaryLabel, active, onClick }) {
  return (
    <button
      type="button"
      onClick={onClick}
      aria-pressed={active}
      className={` artist-option ${
        active
          ? "option-selected"
          : "option-idle"
      }`}
    >
      <span
        className={` check-mark ${
          active ? "checked" : "unchecked"
        }`}
      >
        {active && <Check aria-hidden="true" className="icon-mini" />}
      </span>
      <span className="min-inline">
        <span className="option-name">{label}</span>
        {secondaryLabel && secondaryLabel !== label && (
          <span className="option-alias">
            {secondaryLabel}
          </span>
        )}
      </span>
    </button>
  );
}

function buildMonthCells(month) {
  const year = month.getFullYear();
  const monthIndex = month.getMonth();
  const firstWeekday = new Date(year, monthIndex, 1).getDay();
  const dayCount = new Date(year, monthIndex + 1, 0).getDate();
  const cells = Array.from({ length: firstWeekday }, () => null);
  for (let day = 1; day <= dayCount; day += 1) {
    cells.push(new Date(year, monthIndex, day));
  }
  return cells;
}

function toIsoDate(date) {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

function normalize(value) {
  return String(value ?? "")
    .normalize("NFKC")
    .toLocaleLowerCase()
    .trim();
}
