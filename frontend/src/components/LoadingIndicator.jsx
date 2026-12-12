import { groups } from "../config/groups.config";
import "./loading-indicator.css";

const palette = Object.fromEntries(groups.map(({ color }, index) => [`--loading-color-${index + 1}`, color]));

export default function LoadingIndicator({ label = "Cargando…", compact = false }) {
  return (
    <div className={compact ? "loading-indicator loading-indicator--compact" : "loading-indicator"}
      role="status" style={palette}>
      <span className="loading-indicator-visual" aria-hidden="true">
        <span className="loading-indicator-logo" />
      </span>
      <span className="loading-indicator-label">{label}</span>
    </div>
  );
}
