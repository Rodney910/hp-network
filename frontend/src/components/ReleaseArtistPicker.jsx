import { Check, Search } from "lucide-react";
import { useMemo, useState } from "react";

const KANA_ROWS = [
  { key: "あ", characters: "あいうえおぁぃぅぇぉ" },
  { key: "か", characters: "かきくけこがぎぐげご" },
  { key: "さ", characters: "さしすせそざじずぜぞ" },
  { key: "た", characters: "たちつてとだぢづでど" },
  { key: "な", characters: "なにぬねの" },
  { key: "は", characters: "はひふへほばびぶべぼぱぴぷぺぽ" },
  { key: "ま", characters: "まみむめも" },
  { key: "や", characters: "やゆよゃゅょ" },
  { key: "ら", characters: "らりるれろ" },
  { key: "わ", characters: "わをんゎ" },
  { key: "A-Z", characters: "" },
];

function ReleaseArtistPicker({
  groups,
  names,
  mode,
  selectedGroupIds,
  selectedNameIds,
  onModeChange,
  onGroupsChange,
  onNamesChange,
  disabled = false,
}) {
  const [nameIndex, setNameIndex] = useState("");
  const [nameSearch, setNameSearch] = useState("");
  const groupMode = mode === "group";
  const selectedIds = groupMode ? selectedGroupIds : selectedNameIds;
  const availableIndexes = useMemo(
    () => new Set(names.map(getKanaRow)),
    [names],
  );
  const visibleNames = useMemo(() => {
    const query = normalize(nameSearch);
    return names.filter((option) => {
      const matchesIndex = !nameIndex || getKanaRow(option) === nameIndex;
      const matchesSearch =
        !query ||
        normalize(option.name).includes(query) ||
        normalize(option.secondaryName).includes(query);
      return matchesIndex && matchesSearch;
    });
  }, [nameIndex, nameSearch, names]);

  function changeMode(nextMode) {
    setNameIndex("");
    setNameSearch("");
    onModeChange(nextMode);
  }

  function toggle(id) {
    const next = selectedIds.includes(id)
      ? selectedIds.filter((value) => value !== id)
      : [...selectedIds, id];

    if (groupMode) onGroupsChange(next);
    else onNamesChange(next);
  }

  return (
    <fieldset
      disabled={disabled}
      className="filter-panel"
    >
      <div className="filter-tabs">
        <TabButton
          label="Grupos"
          active={groupMode}
          onClick={() => changeMode("group")}
        />
        <TabButton
          label="Artistas"
          active={!groupMode}
          onClick={() => changeMode("secondary")}
          disabled={names.length === 0}
        />
      </div>

      <div className="filter-summary">
        <p className="muted-note">
          {selectedIds.length === 0
            ? groupMode
              ? "Elige un grupo o explora el catálogo completo."
              : "Selecciona uno o más artistas."
            : `${selectedIds.length} en la selección`}
        </p>
        {selectedIds.length > 0 && (
          <button
            type="button"
            onClick={() => (groupMode ? onGroupsChange([]) : onNamesChange([]))}
            className="text-action"
          >
            Quitar selección
          </button>
        )}
      </div>

      {groupMode ? (
        <div className="filter-options">
          <OptionPill
            label="Todos"
            active={selectedGroupIds.length === 0}
            onClick={() => onGroupsChange([])}
          />
          {groups.map((group) => (
            <OptionPill
              key={group.id}
              label={group.name}
              active={selectedGroupIds.includes(group.id)}
              onClick={() => toggle(group.id)}
            />
          ))}
        </div>
      ) : (
        <div className="stack-md">
          <label className="search-label">
            <Search
              aria-hidden="true"
              className="search-glyph"
            />
            <span className="sr-only">Buscar artistas</span>
            <input
              value={nameSearch}
              onChange={(event) => setNameSearch(event.target.value)}
              placeholder="Buscar por nombre"
              className="search-input"
            />
          </label>

          <div className="alphabet-bar">
            <IndexButton
              label="Todos"
              active={!nameIndex}
              onClick={() => setNameIndex("")}
            />
            {KANA_ROWS.map((row) => (
              <IndexButton
                key={row.key}
                label={row.key}
                active={nameIndex === row.key}
                disabled={!availableIndexes.has(row.key)}
                onClick={() => setNameIndex(row.key)}
              />
            ))}
          </div>

          <div className="scroll-options">
            {visibleNames.map((option) => (
              <OptionPill
                key={option.id}
                label={option.name}
                active={selectedNameIds.includes(option.id)}
                onClick={() => toggle(option.id)}
              />
            ))}
          </div>

          {visibleNames.length === 0 && (
            <p className="message-empty">
              No se encontraron artistas con esos filtros.
            </p>
          )}
        </div>
      )}
    </fieldset>
  );
}

function TabButton({ label, active, onClick, disabled = false }) {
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

function OptionPill({ label, active, onClick }) {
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
      {active && <Check aria-hidden="true" className="icon-tiny" />}
      {label}
    </button>
  );
}

function IndexButton({ label, active, disabled = false, onClick }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      aria-pressed={active}
      className={` alphabet-key ${
        active
          ? "alphabet-selected"
          : "alphabet-idle"
      }`}
    >
      {label}
    </button>
  );
}

function getKanaRow(option) {
  const normalized = katakanaToHiragana(
    String(option.secondaryName || option.name || "").normalize("NFKC"),
  );
  const firstCharacter = normalized.trim().charAt(0).toLocaleLowerCase();

  const kanaRow = KANA_ROWS.find(
    (row) => row.characters && row.characters.includes(firstCharacter),
  );
  if (kanaRow) return kanaRow.key;
  if (/^[a-z]$/i.test(firstCharacter)) return "A-Z";
  return "A-Z";
}

function katakanaToHiragana(value) {
  return value.replace(/[ァ-ヶ]/g, (character) =>
    String.fromCharCode(character.charCodeAt(0) - 0x60),
  );
}

function normalize(value) {
  return String(value ?? "")
    .normalize("NFKC")
    .toLocaleLowerCase()
    .trim();
}

export default ReleaseArtistPicker;
