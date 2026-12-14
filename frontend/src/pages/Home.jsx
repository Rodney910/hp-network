import { useEffect, useRef, useState } from "react";
import { Activity, BookOpen } from "lucide-react";
import { getHome } from "../services/api";
import HeroBanner from "../components/HeroBanner";
import InformationPanel from "../components/InformationPanel";
import BlogFeed from "../components/BlogFeed";
import LoadingIndicator from "../components/LoadingIndicator";
import "./home.css";

export default function Home() {
  const [data, setData] = useState(() => getHome.peek() ?? null);
  const [error, setError] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const radar = useRef(null);
  useEffect(() => {
    const controller = new AbortController();
    getHome(controller.signal).then((response) => {
      if (!controller.signal.aborted) setData(response);
    }).catch(() => {
      if (!controller.signal.aborted) setError(true);
    });
    return () => controller.abort();
  }, [attempt]);
  useEffect(() => {
    const node = radar.current;
    const observer = new ResizeObserver(() => {
      node.style.setProperty("--radar-height", node.offsetHeight + "px");
    });
    observer.observe(node);
    return () => observer.disconnect();
  }, []);
  return <>
    <HeroBanner news={data?.news} />
    <div className="mobile-switch" role="group" aria-label="Vista de Inicio">
      <label><input type="radio" name="home-view" defaultChecked /><span><BookOpen size={16} />Publicaciones</span></label>
      <label><input type="radio" name="home-view" id="vista-radar" /><span><Activity size={16} />Noticias y eventos</span></label>
    </div>
    <div className="columns">
      <BlogFeed />
      <aside className="radar" ref={radar} aria-label="Noticias, eventos y lanzamientos">
        <div className="section-head"><h2><span className="section-icon mint"><Activity className="icon" /></span>Radar</h2></div>
        {data && <InformationPanel data={data} />}
        {!data && !error && <LoadingIndicator label="Cargando actualidad…" />}
        {(error || data?.unavailable?.length > 0) && <div className="feed-status glass" role="status">
          {error && "No se pudieron actualizar las novedades. "}
          <button onClick={() => { setError(false); setAttempt(n => n + 1); }}>Reintentar</button>
        </div>}
      </aside>
    </div>
  </>;
}
