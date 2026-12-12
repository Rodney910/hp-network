function NewsArtistPicker({ groups, selectedId, onChange }) {
  return (
    <section className="filter-panel">
      <div className="filter-tabs">
        <p className="filter-heading">
          Grupos
        </p>
      </div>

      <div className="filter-options">
        <PickerButton
          label="Todos"
          active={selectedId === null}
          onClick={() => onChange(null)}
        />
        {groups.map((group) => (
          <PickerButton
            key={group.id}
            label={group.name}
            active={selectedId === group.id}
            onClick={() => onChange(group.id)}
          />
        ))}
      </div>
    </section>
  );
}

function PickerButton({ label, active, onClick }) {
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

export default NewsArtistPicker;
