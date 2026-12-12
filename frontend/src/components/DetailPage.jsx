import { ArrowLeft, ExternalLink } from "lucide-react";
import { Link } from "react-router-dom";
import GlassPanel from "./GlassPanel";
import LoadingIndicator from "./LoadingIndicator";

export function DetailPage({
  backTo,
  backLabel,
  sourceUrl,
  children,
}) {
  return (
    <article className="archive-view">
      <Link
        to={backTo}
        className="detail-back"
      >
        <ArrowLeft aria-hidden="true" className="icon-small" />
        {backLabel}
      </Link>

      <GlassPanel>
        {children}

        {sourceUrl && (
          <a
            href={sourceUrl}
            target="_blank"
            rel="noopener noreferrer"
            className="detail-source"
          >
            Abrir la fuente original
            <ExternalLink aria-hidden="true" className="icon-small" />
          </a>
        )}
      </GlassPanel>
    </article>
  );
}

export function DetailLoading() {
  return <LoadingIndicator label="Cargando detalle…" />;
}

export function DetailError({ backTo, backLabel, message }) {
  return (
    <GlassPanel>
      <p className="message-error">{message}</p>
      <Link
        to={backTo}
        className="detail-return"
      >
        {backLabel}
      </Link>
    </GlassPanel>
  );
}
