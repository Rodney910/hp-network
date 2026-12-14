import { Link, useParams, useSearchParams } from "react-router-dom";
import BlogFeed from "../components/BlogFeed";
import ProfileGalleryTab from "../components/ProfileGalleryTab";
import { ProfileMembers, ProfilePhotos, ProfileSocialLinks, ProfileTabs } from "../components/ProfileParts";
import { groups } from "../config/groups.config";
import useDetail from "../hooks/useDetail";
import { getGroupMembers, getMemberProfile } from "../services/api";
import "./member-profile.css";

const tabs = [
  { id: "feed", label: "Feed" },
  { id: "info", label: "Info" },
  { id: "gallery", label: "Galería" },
];

const fieldLabels = {
  "出身地": "Procedencia",
  "生年月日": "Fecha de nacimiento",
  "ハロー！プロジェクト加入": "Ingreso",
  "ニックネーム": "Apodos",
  "血液型": "Tipo de sangre",
  "メンバーカラー": "Color",
  "趣味": "Aficiones",
  "特技": "Habilidades",
  "好きな音楽ジャンル": "Géneros musicales favoritos",
  "好きなスポーツ": "Deportes favoritos",
  "座右の銘": "Lema",
  "アンバサダー": "Embajadora",
  "資格": "Certificaciones",
};
const fieldOrder = new Map(Object.keys(fieldLabels).map((label, index) => [label, index]));
const formatDate = new Intl.DateTimeFormat("es", { dateStyle: "long", timeZone: "UTC" });

function colorLabelInk(hex) {
  const [red, green, blue] = [1, 3, 5].map((offset) => {
    const channel = Number.parseInt(hex.slice(offset, offset + 2), 16) / 255;
    return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
  });
  return red * 0.2126 + green * 0.7152 + blue * 0.0722 > 0.179 ? "#000" : "#fff";
}

function MemberInfo({ profile }) {
  if (!profile.details.length) return <p className="feed-status glass">No hay información oficial disponible.</p>;

  const fields = [...profile.details].sort((left, right) =>
    (fieldOrder.get(left.label) ?? fieldOrder.size) - (fieldOrder.get(right.label) ?? fieldOrder.size),
  );

  return (
    <section className="member-info glass" aria-labelledby="member-info-title">
      <h2 id="member-info-title">Información</h2>
      <dl>
        {fields.map(({ label, value }, index) => (
          <div key={`${label}-${index}`}>
            <dt lang={fieldLabels[label] ? undefined : "ja"}>{fieldLabels[label] ?? label}</dt>
            <dd>
              {label === "生年月日" && profile.birthDate
                ? <time dateTime={profile.birthDate}>{formatDate.format(new Date(profile.birthDate))}</time>
                : <span lang="ja">{value}</span>}
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

function MemberProfileScreen({ group, memberSlug }) {
  const [searchParams] = useSearchParams();
  const activeTab = tabs.find(({ id }) => id === searchParams.get("tab"))?.id ?? "feed";
  const members = useDetail(getGroupMembers, group.id);
  const { data: profile, loading, error } = useDetail(getMemberProfile, group.id, memberSlug);
  const member = members.data?.members.find(({ slug }) => slug === memberSlug);
  const nameEn = profile?.nameEn || member?.nameEn;
  const nameJa = profile?.nameJa || member?.nameJa;
  const name = nameEn || nameJa || "Perfil de integrante";
  const groupPath = `/profiles/${group.id}`;
  const photos = profile?.photos ?? [];
  const color = profile?.color;
  const hasWhiteColor = color?.hex?.toUpperCase() === "#FFFFFF";

  return (
    <article className="group-profile member-profile">
      <nav className="group-breadcrumb" aria-label="Ruta de navegación">
        <Link to="/profiles">Perfiles</Link>
        <span aria-hidden="true">/</span>
        <Link to={groupPath}>{group.name}</Link>
        <span aria-hidden="true">/</span>
        <span aria-current="page">{name}</span>
      </nav>

      <header className={`group-banner member-banner glass${hasWhiteColor ? " member-banner--white" : ""}`}
        style={color?.hex ? { "--member-color": color.hex, "--member-color-ink": colorLabelInk(color.hex) } : undefined}>
        <div className="group-banner-copy member-banner-copy">
          <h1 className="group-banner-title member-banner-title" lang={!nameEn && nameJa ? "ja" : undefined}>{name}</h1>
          {nameEn && nameJa && <p className="member-name-ja" lang="ja">{nameJa}</p>}
          {profile?.nameKana && <p className="member-name-kana" lang="ja">{profile.nameKana}</p>}
          {color?.name && <span className="member-color" lang="ja">{color.name}</span>}
          <ProfileSocialLinks links={profile?.socialLinks} />
        </div>
          <ProfilePhotos photos={photos} fallback={member?.photoUrl ?? profile?.portraitUrl} name={name} loading={loading} />
      </header>

      <div className="group-profile-columns">
        <ProfileMembers groupSlug={group.id} members={members.data?.members} loading={members.loading}
          error={members.error} />
        <div className="group-content">
          <ProfileTabs tabs={tabs} activeTab={activeTab} label="Contenido de la integrante" />
          {activeTab === "feed" && nameJa && <BlogFeed fixedGroupId={group.artistId} fixedAuthor={nameJa} />}
          {activeTab === "info" && profile && <MemberInfo profile={profile} />}
          {activeTab === "gallery" && nameJa && (
            <ProfileGalleryTab groupId={group.artistId} author={nameJa} />
          )}
          {error && <p className="feed-status glass" role="status">No se pudo cargar la ficha oficial.</p>}
        </div>
      </div>
    </article>
  );
}

export default function MemberProfile() {
  const { groupSlug, memberSlug } = useParams();
  const group = groups.find(({ id }) => id === groupSlug);

  if (!group) return (
    <section>
      <h1>Grupo no encontrado</h1>
      <Link className="group-source" to="/profiles">Volver a perfiles</Link>
    </section>
  );

  return <MemberProfileScreen key={`${group.id}/${memberSlug}`} group={group} memberSlug={memberSlug.toLowerCase()} />;
}
