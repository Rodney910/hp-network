import { additionalGroupTags, groups } from "../config/groups.config";

const fallbackTag = {
  tagClass: "tag-neutral",
};

const groupTags = [...groups, ...additionalGroupTags].map((group) => ({
  ...group,
  normalizedAliases: [group.name, ...(group.aliases ?? [])].map(normalizeName),
}));

const groupTagsByArtistId = new Map(
  groupTags
    .filter((group) => group.artistId !== undefined)
    .map((group) => [group.artistId, group]),
);

function GroupTag({ label, artistId, className = "" }) {
  const group = resolveGroup(label, artistId);

  return (
    <span
      className={`artist-tag ${group.color ? "tag-group" : group.tagClass} ${className}`}
      style={group.color ? { "--group-color": group.color } : undefined}
    >
      {label}
    </span>
  );
}

export function GroupTagList({
  labels = [],
  artistIds = [],
  limit,
  className = "",
  tagClassName = "",
}) {
  const visibleLabels =
    limit === undefined ? labels : labels.slice(0, Math.max(0, limit));
  const hiddenCount = labels.length - visibleLabels.length;
  const canPairArtistIds = labels.length === artistIds.length;

  if (labels.length === 0) return null;

  return (
    <div className={` artist-tags ${className}`}>
      {visibleLabels.map((label, index) => (
        <GroupTag
          key={`${label}-${index}`}
          label={label}
          artistId={canPairArtistIds ? artistIds[index] : undefined}
          className={tagClassName}
        />
      ))}
      {hiddenCount > 0 && (
        <span className="tag-overflow">
          +{hiddenCount}
        </span>
      )}
    </div>
  );
}

function resolveGroup(label, artistId) {
  const normalizedLabel = normalizeName(label);
  const groupByName = groupTags.find((group) =>
    group.normalizedAliases.some(
      (alias) =>
        normalizedLabel === alias ||
        normalizedLabel.startsWith(`${alias}:`) ||
        normalizedLabel.startsWith(`${alias}：`),
    ),
  );

  if (groupByName) return groupByName;

  const numericArtistId = Number(artistId);
  if (Number.isInteger(numericArtistId)) {
    return groupTagsByArtistId.get(numericArtistId) ?? fallbackTag;
  }

  return fallbackTag;
}

function normalizeName(value) {
  return String(value ?? "")
    .normalize("NFKC")
    .replace(/[’‘]/g, "'")
    .trim()
    .replace(/^(morning musume|モーニング娘。)\s*'?\d{2}\s*(?=:|$)/i, "$1")
    .toLocaleLowerCase();
}

export default GroupTag;
