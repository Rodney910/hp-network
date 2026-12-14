import ExternalLink from "./ExternalLink";
import { useEffect, useRef } from "react";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { Link, NavLink } from "react-router-dom";
import usePhotoCarousel from "../hooks/usePhotoCarousel";
import LoadingIndicator from "./LoadingIndicator";
import SocialIcon from "./SocialIcon";

const socialNames = new Map([
  ["youtube", "YouTube"], ["x", "X"], ["twitter", "X"], ["instagram", "Instagram"],
  ["tiktok", "TikTok"], ["ameblo", "Ameblo"], ["ameba", "Ameblo"], ["アメブロ", "Ameblo"],
  ["facebook", "Facebook"],
]);

function hideBrokenImage({ currentTarget }) {
  currentTarget.hidden = true;
}

export function ProfileImage({ url, fallback, ...attributes }) {
  function handleError({ currentTarget }) {
    if (fallback && currentTarget.getAttribute("src") !== fallback) currentTarget.src = fallback;
    else currentTarget.hidden = true;
  }

  return <img {...attributes} src={url || fallback} onError={handleError}
    onLoad={({ currentTarget }) => { currentTarget.hidden = false; }} />;
}

export function ProfilePhotos({ photos, name, loading, fallback }) {
  if (!photos.length && fallback) photos = [{ url: fallback }];
  const { index: photoIndex, showPhoto, trackProps } = usePhotoCarousel(photos.length);

  return (
    <div className="group-banner-photo">
      {loading && !photos.length && <LoadingIndicator label="Cargando perfil…" compact />}
      <div className="photo-carousel-track" {...trackProps}>
        {photos.map(({ url, width, height }, index) => (
          <div className="photo-carousel-slide" key={index} aria-hidden={index !== photoIndex}>
            <ProfileImage url={url} fallback={fallback} alt={`${name} · foto ${index + 1}`} width={width} height={height}
              draggable={false} />
          </div>
        ))}
      </div>
      {photoIndex > 0 && (
        <button className="group-photo-chevron group-photo-chevron--previous" type="button"
          aria-label="Foto anterior" onClick={() => showPhoto(photoIndex - 1)}>
          <ChevronLeft size={19} strokeWidth={1.7} aria-hidden="true" />
        </button>
      )}
      {photoIndex < photos.length - 1 && (
        <button className="group-photo-chevron group-photo-chevron--next" type="button"
          aria-label="Siguiente foto" onClick={() => showPhoto(photoIndex + 1)}>
          <ChevronRight size={19} strokeWidth={1.7} aria-hidden="true" />
        </button>
      )}
    </div>
  );
}

export function ProfileSocialLinks({ links }) {
  if (!links?.length) return null;

  return (
    <div className="group-banner-links">
      {links.map(({ platform, url }) => {
        const name = socialNames.get(platform.toLowerCase()) ?? platform;
        return (
          <ExternalLink key={url} className="group-social" href={url} aria-label={name} title={name}>
            <SocialIcon platform={name} />
          </ExternalLink>
        );
      })}
    </div>
  );
}

export function ProfileMembers({ groupSlug, members, loading, error }) {
  return (
    <aside className="group-members" aria-labelledby="group-members-title">
      <h2 id="group-members-title">Integrantes</h2>
      {loading && <LoadingIndicator label="Cargando integrantes…" compact />}
      {error && <p className="feed-status glass" role="status">No se pudo cargar la lista de integrantes.</p>}
      {members?.length > 0 && (
        <ul className="group-member-list" tabIndex={0} aria-labelledby="group-members-title">
          {members.map((member) => (
            <li key={member.slug}>
              <NavLink className="group-member glass" to={`/profiles/${groupSlug}/members/${encodeURIComponent(member.slug)}`} end>
                <div className="group-member-photo">
                  {member.photoUrl && (
                    <img src={member.photoUrl} width="298" height="298" alt="" loading="lazy" onError={hideBrokenImage} />
                  )}
                </div>
                <div className="group-member-copy">
                  <strong lang={member.nameEn ? undefined : "ja"}>{member.nameEn || member.nameJa}</strong>
                  {member.nameEn && <span lang="ja">{member.nameJa}</span>}
                  {member.role && <small lang="ja">{member.role}</small>}
                </div>
              </NavLink>
            </li>
          ))}
        </ul>
      )}
    </aside>
  );
}

export function ProfileTabs({ tabs, activeTab, label }) {
  const tabList = useRef(null);

  useEffect(() => {
    const list = tabList.current;
    const current = list.querySelector('[aria-current="page"]');
    if (!current) return;
    const listBounds = list.getBoundingClientRect();
    const currentBounds = current.getBoundingClientRect();
    if (currentBounds.left < listBounds.left || currentBounds.right > listBounds.right) {
      list.scrollLeft += currentBounds.left - listBounds.left - 8;
    }
  }, [activeTab]);

  return (
    <nav ref={tabList} className="group-tabs glass" aria-label={label}>
      {tabs.map(({ id, label }) => (
        <Link
          key={id}
          to={{ search: id === "feed" ? "" : `?tab=${id}` }}
          aria-current={activeTab === id ? "page" : undefined}
        >
          {label}
        </Link>
      ))}
    </nav>
  );
}

