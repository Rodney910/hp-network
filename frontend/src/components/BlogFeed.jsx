import { useEffect, useMemo, useRef, useState } from "react";
import { ArrowUpRight, BookOpen, Instagram, ListFilter } from "lucide-react";
import { Link } from "react-router-dom";
import { getFeed, getGroupMembers } from "../services/api";
import { groups } from "../config/groups.config";
import useDismissibleDetails from "../hooks/useDismissibleDetails";
import FeedPhotos from "./FeedPhotos";
import GroupTag from "./GroupTag";
import LoadingIndicator from "./LoadingIndicator";
import AmebloPostViewer from "./AmebloPostViewer";

const amebloEntry = /^https:\/\/ameblo\.jp\/([a-z0-9_-]+)\/entry-(\d+)\.html(?:[?#].*)?$/i;

function normalizeName(name) {
  return name?.normalize("NFKC").replace(/\s+/g, "").toLowerCase();
}

function Post({ post, membersByGroup, onOpenPost }) {
  const [failedPortrait, setFailedPortrait] = useState(null);
  const group = groups.find(g => g.artistId === post.groupId);
  const author = normalizeName(post.author);
  const members = group && (membersByGroup[group.id] ?? getGroupMembers.peek(group.id)?.members);
  const member = author && members?.find((member) =>
    normalizeName(member.nameJa) === author || normalizeName(member.nameEn) === author,
  );
  const portrait = member?.photoUrl;
  const profilePath = member?.slug ? `/profiles/${group.id}/members/${encodeURIComponent(member.slug)}` : null;
  const authorName = post.author || group?.name || "Ameblo";
  const source = post.source || "Ameblo";
  const entry = source === "Ameblo" ? post.url.match(amebloEntry) : null;
  const SourceIcon = source === "Instagram" ? Instagram : BookOpen;
  const avatar = portrait && portrait !== failedPortrait
    ? <img src={portrait} alt="" loading="lazy" onError={() => setFailedPortrait(portrait)} />
    : <SourceIcon aria-hidden="true" />;

  function openPost(index, trigger) {
    const [, blog, entryId] = entry;
    onOpenPost(trigger, { ...post, blog, entryId, index, originalUrl: post.photoUrls?.[index] });
  }

  return <article className="post glass">
    <header className="byline">
      {profilePath
        ? <Link className="source-icon" to={profilePath} aria-label={`Ver perfil de ${authorName}`}>{avatar}</Link>
        : <span className="source-icon" aria-hidden="true">{avatar}</span>}
      <div className="identity"><strong>{profilePath ? <Link to={profilePath}>{authorName}</Link> : authorName}</strong>
        <div className="by-meta">{group && <GroupTag label={group.name} artistId={group.artistId} />}
          {post.published && <time className="when" dateTime={post.published}>{new Date(post.published).toLocaleDateString("es", { month: "short", day: "numeric", year: "numeric", timeZone: "Asia/Tokyo" })}</time>}
        </div>
      </div>
    </header>
    <h3 lang="ja">{entry
      ? <button type="button" className="post-open" onClick={(event) => openPost(0, event.currentTarget)}>{post.title}</button>
      : <a href={post.url} target="_blank" rel="noreferrer">{post.title}</a>}
    </h3>
    {post.excerpt && (entry
      ? <button type="button" className="post-body post-open" lang="ja"
          onClick={(event) => openPost(0, event.currentTarget)}>{post.excerpt}</button>
      : <p className="post-body" lang="ja">{post.excerpt}</p>)}
    {source === "Instagram" && !post.image && <iframe className="instagram-embed"
      loading="lazy" title={"Instagram · " + post.author}
      src={post.url.replace(/\/$/, "") + "/embed/"} referrerPolicy="strict-origin-when-cross-origin" />}
    {source === "Ameblo" && post.photoUrls?.length > 0 && (
      <FeedPhotos photos={post.photoUrls} postUrl={post.url} onOpen={entry ? openPost : undefined} />
    )}
    {source === "Instagram" && post.image && <a href={post.url} className="post-photo" aria-label={post.title} target="_blank" rel="noreferrer"><img src={post.image} loading="lazy" referrerPolicy="no-referrer" alt="" /></a>}
    <a className="source-link" href={post.url} target="_blank" rel="noreferrer">{source} <ArrowUpRight size={15} /></a>
  </article>;
}

function FeedPosts({ filters, onOptions, onOpenPost }) {
  const loadMarker = useRef(null);
  const [cursor, setCursor] = useState(null);
  const [posts, setPosts] = useState(() => getFeed.peek(filters)?.items ?? []);
  const [next, setNext] = useState(null);
  const [status, setStatus] = useState("loading");
  const [attempt, setAttempt] = useState(0);
  const [membersByGroup, setMembersByGroup] = useState({});
  const memberGroups = useMemo(() => {
    const groupIds = new Set(posts.filter((post) => post.author).map((post) => post.groupId));
    return groups.filter(({ artistId }) => groupIds.has(artistId)).map(({ id }) => id).join(",");
  }, [posts]);

  useEffect(() => {
    if (!memberGroups) return;

    const controller = new AbortController();
    for (const slug of memberGroups.split(",")) {
      getGroupMembers(slug, controller.signal).then(({ members }) => {
        if (!controller.signal.aborted) setMembersByGroup(previous => ({ ...previous, [slug]: members }));
      }).catch(() => { /* The post keeps its source icon. */ });
    }
    return () => controller.abort();
  }, [memberGroups]);

  useEffect(() => {
    const controller = new AbortController();
    let retry;
    getFeed({ ...filters, after: cursor }, controller.signal).then(page => {
      if (controller.signal.aborted) return;
      setPosts(previous => {
        if (cursor) return [...previous, ...page.items];
        return page.syncing && !page.items.length ? previous : page.items;
      });
      if (!cursor) onOptions({ groups: page.groups ?? [], authors: page.authors ?? [], sources: page.sources ?? [] });
      setNext(page.next);
      setStatus(page.syncing && !page.items.length ? "loading" : "ready");
      if (page.syncing && !cursor) retry = window.setTimeout(() => setAttempt(n => n + 1), 15000);
    }).catch(() => { if (!controller.signal.aborted) setStatus("error"); });
    return () => { controller.abort(); window.clearTimeout(retry); };
  }, [cursor, attempt, filters, onOptions]);

  useEffect(() => {
    const marker = loadMarker.current;
    if (status !== "ready" || !next || next === cursor || !marker) return;

    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      observer.disconnect();
      setStatus("loading");
      setCursor(next);
    }, { rootMargin: "0px 0px 480px" });

    observer.observe(marker);
    return () => observer.disconnect();
  }, [cursor, next, status]);

  return <>
    {posts.map(post => <Post key={post.url} post={post} membersByGroup={membersByGroup} onOpenPost={onOpenPost} />)}
    {status === "loading" && (cursor || !posts.length) && <LoadingIndicator label="Cargando publicaciones…" compact={posts.length > 0} />}
    {status === "error" && <div className="feed-status glass" role="status">No se pudieron cargar las publicaciones. <button onClick={() => { setStatus("loading"); setAttempt(n => n + 1); }}>Reintentar</button></div>}
    {status === "ready" && !posts.length && <p className="feed-status glass">Aún no hay publicaciones.</p>}
    {status === "ready" && next && <div ref={loadMarker} className="feed-load-marker" aria-hidden="true" />}
  </>;
}

export default function BlogFeed({ fixedGroupId, fixedAuthor } = {}) {
  const [filters, setFilters] = useState({ groupId: "", author: "", source: "" });
  const requestFilters = useMemo(
    () => ({ ...filters, groupId: fixedGroupId ?? filters.groupId, author: fixedAuthor ?? filters.author }),
    [filters, fixedGroupId, fixedAuthor],
  );
  const [options, setOptions] = useState({ groups: [], authors: [], sources: [] });
  const [selected, setSelected] = useState(null);
  const postTrigger = useRef(null);
  const filterMenu = useDismissibleDetails();

  function openPost(trigger, reference) {
    postTrigger.current = trigger;
    setSelected(reference);
  }

  function change(event) {
    const select = event.currentTarget;
    const { name, value } = select;
    const menu = select.closest("details");

    setFilters(previous => ({ ...previous, [name]: value }));
    menu.open = false;
    menu.querySelector("summary").focus({ preventScroll: true });
  }
  return <section className="feed" aria-label="Feed">
    <div className="section-head">
      <h2><span className="section-icon"><BookOpen className="icon" /></span>Feed</h2>
      <details ref={filterMenu} className="feed-filters">
        <summary className="recency"><ListFilter className="icon" />{Object.values(filters).some(Boolean) ? "Con filtros" : "Más recientes"}</summary>
        <div className="feed-filter-menu glass">
          <label>Fuente<select name="source" value={filters.source} onChange={change}><option value="">Todas las fuentes</option>
            {options.sources.map(source => <option key={source}>{source}</option>)}</select></label>
          {fixedGroupId == null && <label>Grupo<select name="groupId" value={filters.groupId} onChange={change}><option value="">Todos los grupos</option>
            {options.groups.map(id => <option value={id} key={id}>{groups.find(group => group.artistId === id)?.name ?? id}</option>)}</select></label>}
          {fixedAuthor == null && <label>Autora<select name="author" value={filters.author} onChange={change}><option value="">Todas las autoras</option>
            {options.authors.map(author => <option key={author}>{author}</option>)}</select></label>}
        </div>
      </details>
    </div>
    <FeedPosts key={JSON.stringify(requestFilters)} filters={requestFilters} onOptions={setOptions} onOpenPost={openPost} />
    {selected && <AmebloPostViewer reference={selected} onClose={() => {
      setSelected(null);
      postTrigger.current?.focus({ preventScroll: true });
    }} />}
  </section>;
}
