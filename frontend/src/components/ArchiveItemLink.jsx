import { Link } from "react-router-dom";
import ExternalLink from "./ExternalLink";

export default function ArchiveItemLink({ navigation, className, returnTo, children }) {
  if (!navigation) return <div className={className}>{children}</div>;

  if (navigation.type === "external") {
    return <ExternalLink className={className} href={navigation.href}>
      {children}
    </ExternalLink>;
  }

  return <Link className={className} to={navigation.to} state={{ from: returnTo }}>
    {children}
  </Link>;
}
