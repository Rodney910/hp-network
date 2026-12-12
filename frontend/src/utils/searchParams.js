export function readPositiveInt(searchParams, key, fallback = 1) {
  const value = Number(searchParams.get(key));
  return Number.isInteger(value) && value > 0 ? value : fallback;
}

export function readOptionalInt(searchParams, key) {
  const value = Number(searchParams.get(key));
  return Number.isInteger(value) && value > 0 ? value : null;
}

export function readIntList(searchParams, key) {
  return parseIntList(searchParams.get(key));
}

export function readStringList(searchParams, key) {
  return parseStringList(searchParams.get(key));
}

export function parseIntList(value) {
  return unique(
    (value ?? "")
      .split(",")
      .map(Number)
      .filter((item) => Number.isInteger(item) && item > 0),
  );
}

export function parseStringList(value) {
  return unique(
    (value ?? "")
      .split(",")
      .map((item) => item.trim())
      .filter(Boolean),
  );
}

export function updateSearchParams(
  setSearchParams,
  updates,
  { replace = false, resetPage = true } = {},
) {
  setSearchParams(
    (current) => {
      const next = new URLSearchParams(current);

      Object.entries(updates).forEach(([key, value]) => {
        if (
          value === undefined ||
          value === null ||
          value === false ||
          value === "" ||
          (Array.isArray(value) && value.length === 0)
        ) {
          next.delete(key);
          return;
        }

        next.set(key, Array.isArray(value) ? value.join(",") : String(value));
      });

      if (resetPage && !Object.hasOwn(updates, "page")) {
        next.delete("page");
      }

      return next;
    },
    { replace },
  );
}

function unique(values) {
  return [...new Set(values)];
}
