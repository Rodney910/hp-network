import { Globe2 } from "lucide-react";

const platforms = new Map([
  ["ameblo", { id: "ameba", color: "#2D8C3C" }],
  ["tiktok", { id: "tiktok", color: "#000000" }],
  ["youtube", { id: "youtube", color: "#FF0033" }],
  ["instagram", { id: "instagram", color: "#E4405F" }],
  ["facebook", { id: "facebook", color: "#0866FF" }],
  ["x", { id: "x", color: "#000000" }],
]);

export default function SocialIcon({ platform, size = 18 }) {
  const social = platforms.get(platform.toLowerCase());
  if (!social) return <Globe2 size={size} aria-hidden="true" />;

  return (
    <svg className="social-icon" width={size} height={size} viewBox="0 0 24 24"
      style={{ "--brand-color": social.color }} fill="currentColor" aria-hidden="true" focusable="false">
      <use href={`/images/social-icons.svg#${social.id}`} />
    </svg>
  );
}
