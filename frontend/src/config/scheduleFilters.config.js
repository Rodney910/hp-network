const CATEGORY_SECTIONS = [
  { label: "Lanzamientos", types: ["RELEASE"] },
  { label: "Eventos", types: ["CONCERT", "EVENT", "STAGE", "STREAM"] },
  { label: "Medios", types: ["TV", "RADIO", "MAGAZINE", "WEB"] },
  { label: "Aniversarios", types: ["BIRTHDAY", "ANNIVERSARY"] },
  { label: "Otros", types: ["OTHER"] },
  { label: "Entradas", types: ["TICKET"] },
];

export const scheduleTypeLabels = {
  RELEASE: "Lanzamiento",
  CONCERT: "Concierto",
  EVENT: "Evento",
  STAGE: "Teatro",
  STREAM: "Transmisión",
  TV: "TV",
  RADIO: "Radio",
  MAGAZINE: "Revista",
  WEB: "Web",
  BIRTHDAY: "Cumpleaños",
  ANNIVERSARY: "Aniversario",
  OTHER: "Otro",
  TICKET: "Entradas",
};

export function getScheduleCategorySections(eventOnly) {
  return eventOnly
    ? CATEGORY_SECTIONS.filter((section) => section.types.includes("EVENT"))
    : CATEGORY_SECTIONS;
}
