export function getScheduleNavigation(item) {
  const destinationKind = item.destinationKind ?? "";
  const destinationId = item.destinationId;

  if (destinationKind === "event" || (!destinationKind && item.eventId)) {
    return {
      type: "route",
      to: `/schedules/${String(item.date).slice(0, 4)}/${item.id}`,
    };
  }

  if (destinationKind === "release" && destinationId) {
    return { type: "route", to: `/releases/${destinationId}` };
  }

  if (destinationKind === "news" && destinationId) {
    return { type: "route", to: `/news/${destinationId}` };
  }

  if (
    (destinationKind === "external" || destinationKind === "internal") &&
    item.url
  ) {
    return {
      type: "external",
      href: item.url,
      opensInNewTab: Boolean(item.opensInNewTab),
    };
  }

  if (destinationKind === "none") return null;

  // Backward-compatible fallback for API responses without destination metadata.
  return {
    type: "route",
    to: `/schedules/${String(item.date).slice(0, 4)}/${item.id}`,
  };
}
