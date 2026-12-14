import { useEffect, useState } from "react";
import { ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import { groups } from "../config/groups.config";
import { getGroupProfiles } from "../services/api";
import { ProfileImage, ProfileSocialLinks } from "../components/ProfileParts";
import "./profiles.css";

export default function Profiles() {
  const [officialProfiles, setOfficialProfiles] = useState(() => getGroupProfiles.peek()?.groups ?? []);

  useEffect(() => {
    const controller = new AbortController();
    getGroupProfiles(controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) setOfficialProfiles(data.groups);
      })
      .catch(() => {
        // The local catalog provides a complete listing when the API is unavailable.
      });
    return () => controller.abort();
  }, []);

  return (
    <section aria-labelledby="profiles-title">
      <header className="profiles-heading">
        <h1 id="profiles-title">Perfiles</h1>
        <p>Grupos e integrantes de Hello! Project</p>
      </header>
      <ul className="profiles-grid">
        {groups.map((group, index) => {
          const profile = officialProfiles.find(({ artistId }) => artistId === group.artistId);
          const photoUrl = profile?.photos?.[0]?.url;
          const titleId = `profile-name-${group.id}`;
          const latinNameId = `profile-latin-name-${group.id}`;
          const name = profile?.name ?? group.desc;

          return (
            <li key={group.id} className="profile-card" style={{ "--group-color": group.color }}>
              <span className="profile-card-photo">
                <ProfileImage url={photoUrl} fallback={group.img} alt="" width="1500" height="1000"
                  loading={index < 2 ? "eager" : "lazy"} />
              </span>
              <div className="profile-card-body">
                <div className="profile-card-copy">
                  <Link className="profile-card-link" to={`/profiles/${group.id}`}
                    aria-labelledby={name === group.name ? titleId : `${titleId} ${latinNameId}`}>
                    <strong id={titleId} lang={name !== group.name ? "ja" : undefined}>{name}</strong>
                  </Link>
                  <span id={latinNameId}>{group.name}</span>
                  <ProfileSocialLinks links={profile?.socialLinks} />
                </div>
                <span className="profile-card-chevron" aria-hidden="true">
                  <ChevronRight size={16} strokeWidth={1.5} />
                </span>
              </div>
            </li>
          );
        })}
      </ul>
    </section>
  );
}
