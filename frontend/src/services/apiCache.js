const storagePrefix = "haronavi:api:v1:";
const maxEntries = 96;
const maxStoredSize = 64 * 1024;
const memory = new Map();

export function readCachedResponse(url, { maxAge, persist }) {
  const key = url.href;
  let entry = memory.get(key);
  if (entry && Date.now() - entry.savedAt < maxAge) return entry;
  if (!persist?.(url)) return undefined;

  try {
    const storageKey = storagePrefix + key;
    entry = JSON.parse(window.localStorage.getItem(storageKey));
    if (entry && Number.isFinite(entry.savedAt) && entry.data != null) {
      if (Date.now() - entry.savedAt < maxAge) {
        remember(key, entry);
        return entry;
      }
      window.localStorage.removeItem(storageKey);
    }
  } catch {
    // Storage can be unavailable or full.
  }
  return undefined;
}

export function removeCachedResponse(url) {
  memory.delete(url.href);
  try {
    window.localStorage.removeItem(storagePrefix + url.href);
  } catch {
    // Storage can be unavailable.
  }
}

export function saveCachedResponse(url, data, { persist }) {
  const key = url.href;
  const entry = { data, savedAt: Date.now() };
  remember(key, entry);
  if (!persist?.(url)) return;

  try {
    const serialized = JSON.stringify(entry);
    if (serialized.length <= maxStoredSize) {
      window.localStorage.setItem(storagePrefix + key, serialized);
    }
  } catch {
    // In-memory navigation still works when persistent storage is unavailable.
  }
}

function remember(key, entry) {
  memory.delete(key);
  memory.set(key, entry);
  if (memory.size > maxEntries) memory.delete(memory.keys().next().value);
}
