const officialArticle = /^https?:\/\/(?:www\.)?helloproject\.com\/(?:[^/]+\/)?news\/(\d+)\/?(?:[?#].*)?$/i;

export function getNewsNavigation(item) {
  const href = item.url?.trim();
  if (!href || !/^https?:\/\//i.test(href)) return null;

  try {
    new URL(href);
  } catch {
    return null;
  }

  const articleId = href.match(officialArticle)?.[1];
  if (item.type?.toUpperCase() === "NEWS" && articleId && articleId === String(item.id)) {
    return { type: "route", to: "/news/" + articleId };
  }

  return { type: "external", href, opensInNewTab: Boolean(item.opensInNewTab) };
}
