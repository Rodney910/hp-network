import { useEffect, useRef } from "react";
import { BookOpen, ChevronLeft, ChevronRight, Facebook, Globe2, Instagram, Music2, Youtube } from "lucide-react";
import { Link, NavLink } from "react-router-dom";
import usePhotoCarousel from "../hooks/usePhotoCarousel";
import LoadingIndicator from "./LoadingIndicator";

const socialPlatforms = {
  youtube: { name: "YouTube", icon: Youtube },
  x: { name: "X" },
  twitter: { name: "X" },
  instagram: { name: "Instagram", icon: Instagram },
  tiktok: { name: "TikTok", icon: Music2 },
  ameblo: { name: "Ameblo", icon: BookOpen },
  facebook: { name: "Facebook", icon: Facebook },
};

function hideBrokenImage({ currentTarget }) {
  currentTarget.hidden = true;
}

export function ProfilePhotos({ photos, name, loading }) {
  const { index: photoIndex, showPhoto, trackProps } = usePhotoCarousel(photos.length);

  return (
    <div className="group-banner-photo">
      {loading && <LoadingIndicator label="Cargando perfil…" compact />}
      <div className="photo-carousel-track" {...trackProps}>
        {photos.map(({ url, width, height }, index) => (
          <div className="photo-carousel-slide" key={url} aria-hidden={index !== photoIndex}>
            <img src={url} alt={`${name} · foto ${index + 1}`} width={width} height={height}
              draggable={false} onError={hideBrokenImage} />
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
        const social = socialPlatforms[platform] ?? { name: platform, icon: Globe2 };
        const Icon = social.icon;
        return (
          <a key={url} className="group-social" href={url} target="_blank" rel="noreferrer"
            aria-label={social.name} title={social.name}>
            {Icon ? <Icon size={17} aria-hidden="true" /> : <span aria-hidden="true">{social.name}</span>}
          </a>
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

