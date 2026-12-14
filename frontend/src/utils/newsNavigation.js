const officialDetail = /^https?:\/\/(?:www\.)?helloproject\.com\/(?:[^/?#]+\/)?(news|event|release)\/([\w-]+)\/?(?:[?#].*)?$/i;

export function getNewsNavigation(item) {
  const href = item.url?.trim();
  if (!href || !/^https?:\/\//i.test(href)) return null;

  try {
    new URL(href);
  } catch {
    return null;
  }

  const match = href.match(officialDetail);
  if (match) {
    const section = match[1].toLowerCase();
    const id = match[2];
    if (section === "event" || section === "release") {
      return { type: "route", to: "/" + section + "s/" + id };
    }
    if (item.type?.toUpperCase() === "NEWS" && /^\d+$/.test(id) && id === String(item.id)) {
      return { type: "route", to: "/news/" + id };
    }
  }

  return { type: "external", href };
}

export function getNewsBackLabel(from, fallback) {
  if (from === "/") return "Volver al inicio";
  if (typeof from !== "string") return fallback;
  if (/^\/news(?:\?|$)/.test(from)) return "Volver a noticias";
  if (from.startsWith("/profiles/")) return "Volver al perfil";
  return fallback;
}
