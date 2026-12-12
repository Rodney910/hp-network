import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { CalendarDays, Disc3, Globe2, Newspaper, Ticket, Users } from "lucide-react";
import { Link, matchPath, NavLink, useLocation } from "react-router-dom";
import { groups } from "../config/groups.config";
import "./layout.css";

function HomeIcon({ className = "" }) {
  return <svg className={`home-icon ${className}`} width="24" height="24" viewBox="146 146 108 148"
    preserveAspectRatio="none" aria-hidden="true">
    <use href="/images/haronavi.svg#haronavi-star" />
  </svg>;
}

const sections = [
  { to: "/", label: "Inicio", icon: HomeIcon },
  { to: "/profiles", label: "Perfiles", icon: Users },
  { to: "/news", label: "Noticias", icon: Newspaper },
  { to: "/events", label: "Eventos", icon: Ticket },
  { to: "/schedules", label: "Agenda", icon: CalendarDays },
  { to: "/releases", label: "Lanzamientos", icon: Disc3 },
];
const dockSections = [sections[1], sections[2], sections[0], sections[3], sections[5]];

function Brand() {
  return <Link className="brand" to="/" aria-label="Inicio HaroNavi">
    <span className="brand-mark" aria-hidden="true" />
    <div><strong>HaroNavi</strong><span>Hello! Project Fan Hub</span></div>
  </Link>;
}

function MobileDock() {
  const [collapsed, setCollapsed] = useState(false);
  const homeLink = useRef(null);
  const restoreFocus = useRef(false);

  useEffect(() => {
    if (!collapsed && restoreFocus.current) {
      homeLink.current?.focus({ preventScroll: true });
      restoreFocus.current = false;
    }
  }, [collapsed]);

  useEffect(() => {
    let anchor = window.scrollY;
    function onScroll() {
      const y = Math.max(0, window.scrollY);
      if (y <= 16 || anchor - y >= 8) setCollapsed(false);
      else if (y - anchor >= 16) setCollapsed(true);
      else return;
      anchor = y;
    }
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  return <nav className={collapsed ? "dock glass is-collapsed" : "dock glass"} aria-label="Navegación móvil">
    <ul hidden={collapsed}>{dockSections.map(({ to, label, icon: Icon }) =>
      <li key={to}>
        <NavLink to={to} ref={to === "/" ? homeLink : undefined} end={to === "/"} aria-label={label}>
          <span><Icon className="icon" aria-hidden="true" /></span>
        </NavLink>
      </li>)}</ul>
    {collapsed && <button type="button" aria-label="Expandir navegación" onClick={() => {
      restoreFocus.current = true;
      setCollapsed(false);
    }}><HomeIcon /></button>}
  </nav>;
}

export default function Layout({ children }) {
  const { pathname } = useLocation();
  const section = sections.find(({ to }) => pathname === to || pathname.startsWith(to + "/"));
  const profileMatch = matchPath({ path: "/profiles/:groupSlug", end: false }, pathname);
  const profileGroup = groups.find(({ id }) => id === profileMatch?.params.groupSlug);
  const isProfiles = Boolean(matchPath("/profiles/*", pathname));

  useLayoutEffect(() => {
    const previous = window.history.scrollRestoration;
    window.history.scrollRestoration = "manual";
    return () => { window.history.scrollRestoration = previous; };
  }, []);

  useLayoutEffect(() => {
    window.scrollTo({ top: 0, left: 0, behavior: "instant" });
  }, [pathname]);

  return <div
    className={profileGroup ? "group-theme" : undefined}
    style={profileGroup ? { "--group-color": profileGroup.color } : undefined}
  >
    <div className="atmosphere" aria-hidden="true"><div className="ribbon" /></div>
    <div className="shell">
      <aside className="rail glass">
        <Brand />
        <nav aria-label="Navegación principal">{sections.map(({ to, label, icon: Icon }) =>
          <NavLink key={to} to={to} end={to === "/"} className={({ isActive }) => isActive ? "navrow current" : "navrow"}>
            <Icon className="icon" /><span>{label}</span>
          </NavLink>)}</nav>
        <div className="timezone"><Globe2 className="icon" />Hora de Japón<b>JST</b></div>
      </aside>
      <main>
        <header className={isProfiles ? "mast mast--profiles" : "mast"}>
          {!isProfiles && <h1>{section?.label}</h1>}<Brand />
          <span className="mast-date desktop-date"><CalendarDays className="icon" />{new Intl.DateTimeFormat("es", { timeZone: "Asia/Tokyo", weekday: "long", month: "short", day: "numeric" }).format(new Date())}</span>
          <Link className="mast-date mobile-schedule" to="/schedules"><CalendarDays className="icon" />Agenda</Link>
        </header>
        {children}
      </main>
    </div>
    <MobileDock key={pathname} />
  </div>;
}
