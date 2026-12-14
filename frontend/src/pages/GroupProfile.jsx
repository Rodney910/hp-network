import { useId, useState } from "react";
import { ChevronRight } from "lucide-react";
import { Link, useParams, useSearchParams } from "react-router-dom";
import BlogFeed from "../components/BlogFeed";
import GroupArchive from "../components/GroupArchive";
import ProfileGalleryTab from "../components/ProfileGalleryTab";
import { ProfileMembers, ProfilePhotos, ProfileSocialLinks, ProfileTabs } from "../components/ProfileParts";
import { groups } from "../config/groups.config";
import useDetail from "../hooks/useDetail";
import { getGroupMembers, getGroupProfile } from "../services/api";
import "./group-profile.css";

const tabs = [
  { id: "feed", label: "Feed" },
  { id: "news", label: "Noticias" },
  { id: "events", label: "Eventos" },
  { id: "schedules", label: "Agenda" },
  { id: "releases", label: "Lanzamientos" },
  { id: "gallery", label: "Galería" },
];

function hideBrokenImage({ currentTarget }) {
  currentTarget.hidden = true;
}

function GroupBanner({ group, profile, loading, error }) {
  const logoFilterId = useId();
  const bioId = useId();
  const [bioOpen, setBioOpen] = useState(false);

  return (
    <header className="group-banner glass">
      <div className="group-banner-copy" data-bio-open={profile?.description ? bioOpen : undefined}>
        <h1 className="group-banner-title">
          {profile?.logoUrl && (
            <>
              <svg className="group-logo-filter" width="0" height="0" aria-hidden="true">
                <filter id={logoFilterId} colorInterpolationFilters="sRGB">
                  <feFlood style={{ floodColor: "var(--group-color)" }} result="logo-color" />
                  <feComposite in="logo-color" in2="SourceAlpha" operator="in" />
                </filter>
              </svg>
              <img className="group-banner-logo" src={profile.logoUrl} alt=""
                style={{ filter: `url("#${logoFilterId}")` }} onError={hideBrokenImage} />
            </>
          )}
          <span>{group.name}</span>
        </h1>
        <ProfileSocialLinks links={profile?.socialLinks} />
        {profile?.description && (
          <>
            <button type="button" className="group-bio-toggle" aria-expanded={bioOpen}
              aria-controls={bioId} onClick={() => setBioOpen(open => !open)}>
              <ChevronRight size={16} aria-hidden="true" />
              Presentación del grupo
            </button>
            <div id={bioId} className="group-bio" role="region" aria-label="Presentación del grupo"
              tabIndex={bioOpen ? 0 : -1} aria-hidden={!bioOpen}>
              <p lang="ja">{profile.description}</p>
            </div>
          </>
        )}
        {error && <p className="group-banner-status" role="status">El perfil oficial no está disponible por el momento.</p>}
      </div>
      <ProfilePhotos photos={profile?.photos ?? []} fallback={group.img} name={group.name} loading={loading} />
    </header>
  );
}

function GroupProfileScreen({ group }) {
  const [searchParams] = useSearchParams();
  const activeTab = tabs.find(({ id }) => id === searchParams.get("tab"))?.id ?? "feed";
  const profile = useDetail(getGroupProfile, group.id);
  const members = useDetail(getGroupMembers, group.id);

  return (
    <article className="group-profile">
      <nav className="group-breadcrumb" aria-label="Ruta de navegación">
        <Link to="/profiles">Perfiles</Link>
        <span aria-hidden="true">/</span>
        <span aria-current="page">{group.name}</span>
      </nav>

      <GroupBanner group={group} profile={profile.data} loading={profile.loading} error={profile.error} />

      <div className="group-profile-columns">
        <ProfileMembers groupSlug={group.id} members={members.data?.members} loading={members.loading} error={members.error} />
        <div className="group-content">
          <ProfileTabs tabs={tabs} activeTab={activeTab} label="Contenido del grupo" />
          {activeTab === "feed" && <BlogFeed fixedGroupId={group.artistId} />}
          {activeTab === "gallery" && (
            <ProfileGalleryTab groupId={group.artistId} official={{
              groupSlug: group.id,
              name: group.name,
              photos: profile.data?.photos,
              loading: profile.loading,
              members: members.data?.members,
              membersLoading: members.loading,
              membersError: members.error,
            }} />
          )}
          {activeTab !== "feed" && activeTab !== "gallery" && (
            <GroupArchive key={activeTab} section={activeTab} artistId={group.artistId} />
          )}
        </div>
      </div>
    </article>
  );
}

export default function GroupProfile() {
  const { groupSlug } = useParams();
  const group = groups.find(({ id }) => id === groupSlug);

  if (!group) return (
    <section>
      <h1>Grupo no encontrado</h1>
      <Link className="group-source" to="/profiles">Volver a perfiles</Link>
    </section>
  );

  return <GroupProfileScreen key={group.id} group={group} />;
}
