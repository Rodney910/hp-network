import ExternalLink from "./ExternalLink";
import { useEffect, useMemo, useRef, useState } from "react";
import { ArrowUpRight, BookOpen, UserRound } from "lucide-react";
import SocialIcon from "./SocialIcon";
import { Link } from "react-router-dom";
import { getFeed, getGroupMembers } from "../services/api";
import { groups } from "../config/groups.config";
import FeedFilters from "./FeedFilters";
import FeedPhotos from "./FeedPhotos";
import GroupTag from "./GroupTag";
import LoadingIndicator from "./LoadingIndicator";
import PostViewer from "./PostViewer";

const amebloEntry = /^https:\/\/ameblo\.jp\/([a-z0-9_-]+)\/entry-(\d+)\.html(?:[?#].*)?$/i;

function normalizeName(name) {
  return name?.normalize("NFKC").replace(/\s+/g, "").toLowerCase();
}

const instagramEntry = /^https:\/\/www\.instagram\.com\/(?:p|reel)\/([\w-]+)\/?$/;

function Post({ post, membersByGroup, onOpenPost, viewerOpen }) {
  const [failedPortrait, setFailedPortrait] = useState(null);
  const group = groups.find(g => g.artistId === post.groupId);
  const author = normalizeName(post.author);
  const members = group && (membersByGroup[group.id] ?? getGroupMembers.peek(group.id)?.members);
  const member = author && members?.find((member) =>
    normalizeName(member.nameJa) === author || normalizeName(member.nameEn) === author,
  );
  const portrait = member?.photoUrl;
  const profilePath = member?.slug ? `/profiles/${group.id}/members/${encodeURIComponent(member.slug)}` : null;
  const authorName = member?.nameJa || post.author || group?.name || "Ameblo";
  const romaji = member?.nameEn?.trim();
  const source = post.source || "Ameblo";
  const entry = source === "Ameblo" ? post.url.match(amebloEntry) : null;
  const shortcode = source === "Instagram" && post.photoUrls?.length ? post.url.match(instagramEntry)?.[1] : undefined;
  const canOpen = Boolean(entry || shortcode);
  const avatar = portrait && portrait !== failedPortrait
    ? <img src={portrait} alt="" loading="lazy" onError={() => setFailedPortrait(portrait)} />
    : <UserRound size={22} aria-hidden="true" />;

  function openPost(index, trigger) {
    const [, blog, entryId] = entry ?? [];
    onOpenPost(trigger, { ...post, source, blog, entryId, shortcode, index, originalUrl: post.photoUrls?.[index] });
  }

  return <article className="post glass">
    <header className="byline">
      {profilePath
        ? <Link className="source-icon" to={profilePath} aria-label={`Ver perfil de ${authorName}`}>{avatar}</Link>
        : <span className="source-icon" aria-hidden="true">{avatar}</span>}
      <div className="identity">
        {profilePath ? (
          <Link to={profilePath}>
            <strong lang="ja">{authorName}</strong>
            {romaji && normalizeName(romaji) !== normalizeName(authorName) && (
              <span className="author-romaji" lang="ja-Latn"> / {romaji}</span>
            )}
          </Link>
        ) : <strong>{authorName}</strong>}
        <div className="by-meta">{group && <GroupTag label={group.name} artistId={group.artistId} />}
          {post.published && <time className="when" dateTime={post.published}>{new Date(post.published).toLocaleDateString("es", { month: "short", day: "numeric", year: "numeric", timeZone: "Asia/Tokyo" })}</time>}
        </div>
      </div>
    </header>
    {post.title && <h3 lang="ja">{canOpen
      ? <button type="button" className="post-open" onClick={(event) => openPost(0, event.currentTarget)}>{post.title}</button>
      : <ExternalLink href={post.url}>{post.title}</ExternalLink>}
    </h3>}
    {post.excerpt && (canOpen
      ? <button type="button" className="post-body post-open" lang="ja"
          onClick={(event) => openPost(0, event.currentTarget)}>{post.excerpt}</button>
      : <p className="post-body" lang="ja">{post.excerpt}</p>)}
    {source === "Instagram" && !post.image && !post.photoUrls?.length && <iframe className="instagram-embed"
      loading="lazy" title={"Instagram · " + post.author}
      src={post.url.replace(/\/$/, "") + "/embed/"} referrerPolicy="strict-origin-when-cross-origin" />}
    {post.photoUrls?.length > 0 ? (
      <FeedPhotos photos={post.photoUrls} videos={post.videoUrls} viewerOpen={viewerOpen} postUrl={post.url}
        onOpen={canOpen ? openPost : undefined} />
    ) : source === "Instagram" && post.image && (
      <ExternalLink href={post.url} className="post-photo">
        <img src={post.image} loading="lazy" referrerPolicy="no-referrer" alt={post.title || "Instagram"} />
      </ExternalLink>
    )}
    <ExternalLink className="source-link" href={post.url}>
      <SocialIcon platform={source} size={16} /> {source} <ArrowUpRight size={15} aria-hidden="true" />
    </ExternalLink>
  </article>;
}

const maxSyncRetries = 4;

function FeedPosts({ filters, onOpenPost, viewerOpen }) {
  const loadMarker = useRef(null);
  const [cursor, setCursor] = useState(null);
  const [posts, setPosts] = useState(() => getFeed.peek(filters)?.items ?? []);
  const [next, setNext] = useState(null);
  const [status, setStatus] = useState("loading");
  const [attempt, setAttempt] = useState(0);
  const syncRetries = useRef(0);
  const [partial, setPartial] = useState(false);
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
        return (page.syncing || page.unavailable) && !page.items.length ? previous : page.items;
      });
      setNext(page.next);
      const waiting = !cursor && page.syncing && syncRetries.current < maxSyncRetries;
      if (waiting) {
        retry = window.setTimeout(() => {
          syncRetries.current += 1;
          setAttempt(n => n + 1);
        }, 15000);
      }
      setPartial(!waiting && (page.unavailable || page.syncing) && page.items.length > 0);
      if (page.items.length) setStatus("ready");
      else if (waiting) setStatus("syncing");
      else if (page.unavailable || page.syncing) setStatus("error");
      else setStatus("ready");
    }).catch(() => { if (!controller.signal.aborted) setStatus("error"); });
    return () => { controller.abort(); window.clearTimeout(retry); };
  }, [cursor, attempt, filters]);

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
    {posts.map(post => <Post viewerOpen={viewerOpen} key={post.url} post={post} membersByGroup={membersByGroup} onOpenPost={onOpenPost} />)}
    {status === "loading" && (cursor || !posts.length) && <LoadingIndicator label="Cargando publicaciones…" compact={posts.length > 0} />}
    {status === "syncing" && <LoadingIndicator label="Sincronizando publicaciones…" compact={posts.length > 0} />}
    {(status === "error" || (status === "ready" && partial)) && <div className="feed-status glass" role="status">
      {status === "error" ? "No se pudieron cargar las publicaciones." : "Algunas fuentes siguen pendientes de actualización."}{" "}
      <button onClick={() => {
        if (status === "ready") setCursor(null);
        syncRetries.current = 0;
        setStatus("loading");
        setAttempt(n => n + 1);
      }}>Reintentar</button>
    </div>}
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
  const [selected, setSelected] = useState(null);
  const postTrigger = useRef(null);

  function openPost(trigger, reference) {
    postTrigger.current = trigger;
    setSelected(reference);
  }

  return <section className="feed" aria-label="Feed">
    <div className="section-head">
      <h2><span className="section-icon"><BookOpen className="icon" /></span>Feed</h2>
      <FeedFilters filters={filters} fixedGroupId={fixedGroupId} fixedAuthor={fixedAuthor} onChange={setFilters} />
    </div>
    <FeedPosts viewerOpen={Boolean(selected)} key={JSON.stringify(requestFilters)} filters={requestFilters} onOpenPost={openPost} />
    {selected && <PostViewer reference={selected} onClose={() => {
      setSelected(null);
      postTrigger.current?.focus({ preventScroll: true });
    }} />}
  </section>;
}
