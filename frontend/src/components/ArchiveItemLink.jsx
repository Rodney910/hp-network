import { Link } from "react-router-dom";

export default function ArchiveItemLink({ navigation, className, returnTo, children }) {
  if (!navigation) return <div className={className}>{children}</div>;

  if (navigation.type === "external") {
    return <a className={className} href={navigation.href}
      target={navigation.opensInNewTab ? "_blank" : undefined} rel="noreferrer">
      {children}
    </a>;
  }

  return <Link className={className} to={navigation.to} state={{ from: returnTo }}>
    {children}
  </Link>;
}
