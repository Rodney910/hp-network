import { groups } from "../config/groups.config";
import "./loading-indicator.css";

const palette = Object.fromEntries(groups.map(({ color }, index) => [`--loading-color-${index + 1}`, color]));

export default function LoadingIndicator({ label = "Cargando…", compact = false }) {
  return (
    <div className={compact ? "loading-indicator loading-indicator--compact" : "loading-indicator"}
      role="status" style={palette}>
      <span className="loading-indicator-visual" aria-hidden="true">
        <svg className="loading-indicator-logo" viewBox="0 0 400 440" focusable="false">
          <g className="loading-star">
            <path d="M197 159 Q200 151 203 159 C213.5 205.7 208.1 207 241 217
              Q249 220 241 223 C208.1 233 213.5 234.3 203 281 Q200 289 197 281
              C186.5 234.3 191.9 233 159 223 Q151 220 159 217 C191.9 207 186.5 205.7 197 159Z" />
          </g>
          <g className="loading-inner-bars">
            <rect x="109" y="86" width="36" height="268" rx="18" />
            <rect x="255" y="86" width="36" height="268" rx="18" />
          </g>
          <g className="loading-connectors">
            <rect x="57" y="207.5" width="45" height="25" rx="7" />
            <path d="M298 180.47 Q298 173.47 302.48 178.85 L338.52 222.1
              Q343 227.47 343 234.47 V259.53 Q343 266.53 338.52 261.15
              L302.48 217.9 Q298 212.53 298 205.53Z" />
          </g>
          <g className="loading-outer-bars">
            <rect x="14" y="20" width="36" height="400" rx="18" />
            <rect x="350" y="20" width="36" height="400" rx="18" />
          </g>
        </svg>
      </span>
      <span className="loading-indicator-label">{label}</span>
    </div>
  );
}
