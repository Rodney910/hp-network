import { useState } from "react";
import { ChevronDown, Layers, ListFilter } from "lucide-react";
import { groups } from "../config/groups.config";
import { getGroupMembers } from "../services/api";
import useDetail from "../hooks/useDetail";
import useDismissibleDetails from "../hooks/useDismissibleDetails";
import SocialIcon from "./SocialIcon";

function FilterForm({ filters, fixedGroupId, onApply }) {
  const [groupId, setGroupId] = useState(filters.groupId);
  const [author, setAuthor] = useState(filters.author);
  const group = groups.find(item => item.artistId === (fixedGroupId ?? groupId));
  const { data, loading, error } = useDetail(getGroupMembers, group?.id);
  const members = data?.members ?? [];
  const selected = members.some(member => member.nameJa === author) ? author : "";

  function changeGroup(id) {
    setGroupId(id);
    setAuthor("");
  }

  function submit(event) {
    event.preventDefault();
    onApply({ groupId, author: selected });
  }

  return (
    <form className="feed-filter-menu glass" onSubmit={submit}>
      {fixedGroupId == null && (
        <label>Grupo
          <select value={groupId} onChange={event => changeGroup(Number(event.target.value) || "")}>
            <option value="">Todos los grupos</option>
            {groups.map(item => <option key={item.id} value={item.artistId}>{item.name}</option>)}
          </select>
        </label>
      )}
      <label>Integrante
        <select value={selected} disabled={!group || !members.length}
          onChange={event => setAuthor(event.target.value)}>
          <option value="">{!group ? "Elige un grupo" : loading ? "Cargando…" : "Todas las integrantes"}</option>
          {members.map(member => (
            <option key={member.slug} value={member.nameJa}>
              {member.nameEn || member.nameJa}
            </option>
          ))}
        </select>
      </label>
      {group && error && <p role="status">No se pudo cargar la lista de integrantes.</p>}
      <div className="feed-filter-actions">
        <button type="button" onClick={() => onApply({ groupId: "", author: "" })}>Limpiar</button>
        <button type="submit" disabled={Boolean(author && loading)}>Aplicar</button>
      </div>
    </form>
  );
}

function MemberFilters({ filters, fixedGroupId, onChange }) {
  const menu = useDismissibleDetails();
  const [open, setOpen] = useState(false);
  const count = Number(Boolean(filters.groupId)) + Number(Boolean(filters.author));

  function close() {
    menu.current.removeAttribute("open");
    menu.current.querySelector("summary").focus({ preventScroll: true });
  }

  function apply({ groupId, author }) {
    if (groupId !== filters.groupId || author !== filters.author) {
      onChange({ ...filters, groupId, author });
    }
    close();
  }

  return (
    <details className="feed-filters" ref={menu}
      onToggle={event => setOpen(event.currentTarget.open)}
      onKeyDown={event => { if (event.key === "Escape") close(); }}>
      <summary className="recency">
        <ListFilter className="icon" aria-hidden="true" /> Filtros
        {count > 0 && <span className="feed-filter-count">{count}</span>}
      </summary>
      {open && <FilterForm filters={filters} fixedGroupId={fixedGroupId} onApply={apply} />}
    </details>
  );
}

export default function FeedFilters({ filters, fixedGroupId, fixedAuthor, onChange }) {
  return (
    <div className="feed-controls">
      <label className="feed-source">
        {filters.source ? <SocialIcon platform={filters.source} size={15} /> : <Layers size={15} aria-hidden="true" />}
        <select aria-label="Fuente" value={filters.source}
          onChange={event => onChange({ ...filters, source: event.target.value })}>
          <option value="">Todas las fuentes</option>
          <option value="Ameblo">Ameblo</option>
          <option value="Instagram">Instagram</option>
        </select>
        <ChevronDown size={14} aria-hidden="true" />
      </label>
      {fixedAuthor == null && <MemberFilters filters={filters} fixedGroupId={fixedGroupId} onChange={onChange} />}
    </div>
  );
}
