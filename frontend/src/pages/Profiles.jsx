import { useEffect, useState } from "react";
import { ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import { groups } from "../config/groups.config";
import { getGroupProfiles } from "../services/api";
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
          const photoUrl = profile?.photoUrls?.[0];
          const titleId = `profile-name-${group.id}`;
          const latinNameId = `profile-latin-name-${group.id}`;
          const name = profile?.name ?? group.desc;

          return (
            <li key={group.id}>
              <Link
                to={`/profiles/${group.id}`}
                className="profile-card"
                style={{ "--group-color": group.color }}
                aria-labelledby={name === group.name ? titleId : `${titleId} ${latinNameId}`}
              >
                <span className="profile-card-photo">
                  {photoUrl && (
                    <img
                      key={photoUrl}
                      src={photoUrl}
                      alt=""
                      width="810"
                      height="533"
                      loading={index < 2 ? "eager" : "lazy"}
                      onError={({ currentTarget }) => {
                        currentTarget.hidden = true;
                      }}
                    />
                  )}
                </span>
                <span className="profile-card-body">
                  <span className="profile-card-copy">
                    <strong id={titleId} lang={name !== group.name ? "ja" : undefined}>{name}</strong>
                    <span id={latinNameId}>{group.name}</span>
                    <em>{group.tagline}</em>
                  </span>
                  <span className="profile-card-chevron" aria-hidden="true">
                    <ChevronRight size={16} strokeWidth={1.5} />
                  </span>
                </span>
              </Link>
            </li>
          );
        })}
      </ul>
    </section>
  );
}
