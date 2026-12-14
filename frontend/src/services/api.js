import { readCachedResponse, removeCachedResponse, saveCachedResponse } from "./apiCache";

const defaultApi = import.meta.env.DEV ? "https://localhost:7289/api" : "/api";
const BASE_URL = new URL(import.meta.env.VITE_API_URL || defaultApi, window.location.origin)
  .href.replace(/\/$/, "");

function apiUrl(path, params = {}) {
  const url = new URL(`${BASE_URL}/${path.replace(/^\//, "")}`);

  Object.entries(params).forEach(([key, value]) => {
    if (value === undefined || value === null || value === "") return;

    if (Array.isArray(value)) {
      value.forEach((item) => url.searchParams.append(key, item));
      return;
    }

    url.searchParams.set(key, value);
  });

  url.searchParams.sort();
  return url;
}

async function fetchJson(url, signal) {
  const response = await fetch(url, { signal });
  if (!response.ok) {
    const message = await response.text();
    const error = new Error(message || `Request failed with status ${response.status}`);
    error.status = response.status;
    throw error;
  }

  return response.json();
}

const minute = 60_000;
const snapshot = { freshFor: 0, maxAge: 24 * 60 * minute, persist: () => true };
const archive = { freshFor: minute, maxAge: 60 * minute };
const profile = { freshFor: 2 * minute, maxAge: 6 * 60 * minute };
const officialProfile = { ...profile, persist: () => true, maxAge: 24 * 60 * minute, forgetMissing: true };
const persistedGroups = new Set(["3", "29", "36", "477", "585", "634", "676"]);

function createReader(makeUrl, policy) {
  async function read(...args) {
    const signal = args.at(-1) instanceof AbortSignal ? args.pop() : undefined;
    const url = makeUrl(...args);
    if (policy.cache && !policy.cache(url)) return fetchJson(url, signal);

    const stored = readCachedResponse(url, policy);
    if (stored && Date.now() - stored.savedAt < policy.freshFor) return stored.data;

    try {
      const response = await fetchJson(url, signal);
      const data = policy.prepare ? policy.prepare(response) : response;
      if (!policy.shouldSave || policy.shouldSave(data)) saveCachedResponse(url, data, policy);
      return data;
    } catch (error) {
      if (policy.forgetMissing && error.status === 404) {
        removeCachedResponse(url);
        throw error;
      }
      if (signal?.aborted || !stored || policy.fallback === false) throw error;
      return stored.data;
    }
  }

  read.peek = (...args) => {
    const url = makeUrl(...args);
    if (policy.cache && !policy.cache(url)) return undefined;
    return readCachedResponse(url, policy)?.data;
  };
  return read;
}

export const getHome = createReader(() => apiUrl("home"), {
  ...snapshot,
  shouldSave: data => !data.unavailable?.length,
  fallback: false,
});

function profileImage(url, versions) {
  const version = versions?.[url];
  return version ? apiUrl(`profiles/images/${encodeURIComponent(version)}`).href : url;
}

function officialPhoto(photo, versions) {
  return { ...photo, originalUrl: photo.url, url: profileImage(photo.url, versions) };
}

export const getGroupProfiles = createReader(() => apiUrl("profiles/groups"), {
  ...officialProfile,
  shouldSave: data => !data.unavailableGroups?.length,
  prepare: data => ({
    ...data,
    groups: data.groups.map(({ imageVersions, ...group }) => ({
      ...group,
      logoUrl: profileImage(group.logoUrl, imageVersions),
      photos: group.photoUrls.map(url => officialPhoto({ url, width: 1500, height: 1000 }, imageVersions)),
    })),
  }),
});

export async function getGroupProfile(slug, signal) {
  const { groups } = await getGroupProfiles(signal);
  const group = groups.find((group) => group.slug === slug);
  if (!group) throw new Error("The official group profile is unavailable.");
  return group;
}

getGroupProfile.peek = (slug) => getGroupProfiles.peek()?.groups.find((group) => group.slug === slug);

export const getGroupMembers = createReader(
  (slug) => apiUrl(`profiles/groups/${encodeURIComponent(slug)}/members`), {
    ...officialProfile,
    prepare: ({ imageVersions, ...roster }) => ({
      ...roster,
      members: roster.members.map(member => ({
        ...member, photoUrl: profileImage(member.photoUrl, imageVersions),
      })),
    }),
  },
);

export const getMemberProfile = createReader(
  (groupSlug, memberSlug) => apiUrl(`profiles/groups/${encodeURIComponent(groupSlug)}/members/${encodeURIComponent(memberSlug)}`),
  {
    ...officialProfile,
    prepare: ({ imageVersions, ...member }) => ({
      ...member,
      portraitUrl: profileImage(member.portraitUrl, imageVersions),
      photos: member.photos.map(photo => officialPhoto(photo, imageVersions)),
    }),
  },
);

export const getNews = createReader((filters) => apiUrl("news", filters), archive);
export const getEvents = createReader((filters) => apiUrl("events", filters), archive);
export const getEventDetail = createReader((id) => apiUrl("events/" + encodeURIComponent(id)), profile);
export const getSchedules = createReader((filters) => apiUrl("schedules", filters), archive);
export const getReleases = createReader((filters) => apiUrl("releases", filters), archive);

export const getNewsDetail = createReader((id) => apiUrl(`news/${encodeURIComponent(id)}`), profile);
export const getReleaseDetail = createReader((id) => apiUrl(`releases/${encodeURIComponent(id)}`), profile);

export const getScheduleDetail = createReader(
  (year, id) => apiUrl(`schedules/${encodeURIComponent(year)}/${encodeURIComponent(id)}`), profile,
);

export function getFilterOptions(signal) {
  return fetchJson(apiUrl("filter-options"), signal);
}

export const getFeed = createReader((filters) => apiUrl("feed", filters), {
  ...snapshot,
  maxAge: 2 * 60 * minute,
  cache: (url) => !url.searchParams.has("after"),
  persist: ({ searchParams }) =>
    [...searchParams.keys()].every((key) => key === "groupId") &&
    (!searchParams.has("groupId") || persistedGroups.has(searchParams.get("groupId"))),
  shouldSave: ({ syncing, unavailable, items }) => (!syncing && !unavailable) || items.length > 0,
  fallback: false,
});

export function getFeedPhotoDownloadUrl(postUrl, index) {
  return `${BASE_URL}/feed/photo?${new URLSearchParams({ postUrl, index })}`;
}

export function getFeedGallery(filters, signal) {
  return fetchJson(apiUrl("feed/gallery", filters), signal);
}

export function getInstagramGallery(filters, signal) {
  return fetchJson(apiUrl("feed/gallery/instagram", filters), signal);
}

export function hasInstagramGallery(groupId, author, signal) {
  return fetchJson(apiUrl("feed/gallery/instagram/available", { groupId, author }), signal);
}

export const getInstagramPost = createReader(
  (shortcode) => apiUrl('feed/posts/instagram/' + encodeURIComponent(shortcode)), {
    ...profile,
    prepare: post => {
      const [title, ...body] = post.caption.split(/\r?\n/);
      return { ...post, source: "Instagram", title, body: body.join("\n") };
    },
  },
);

export const getAmebloPost = createReader(
  (blog, entryId) => apiUrl(`feed/posts/ameblo/${encodeURIComponent(blog)}/${encodeURIComponent(entryId)}`), profile,
);

export function getGalleryPhotoDownloadUrl({ blog, entryId, index }) {
  return apiUrl("feed/gallery/photo", { blog, entryId, index }).href;
}

export function getOfficialPhotoDownloadUrl(url) {
  return apiUrl("profiles/photo", { url }).href;
}
