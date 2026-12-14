import { BrowserRouter, Link, Routes, Route } from "react-router-dom";
import Layout from "./layout/Layout";
import GlassPanel from "./components/GlassPanel";
import Home from "./pages/Home";
import Profiles from "./pages/Profiles";
import GroupProfile from "./pages/GroupProfile";
import MemberProfile from "./pages/MemberProfile";
import News from "./pages/News";
import NewsDetail from "./pages/NewsDetail";
import Events from "./pages/Events";
import EventDetail from "./pages/EventDetail";
import Schedules from "./pages/Schedules";
import ScheduleDetail from "./pages/ScheduleDetail";
import Releases from "./pages/Releases";
import ReleaseDetail from "./pages/ReleaseDetail";

export default function App() {
  return <BrowserRouter>
    <Layout>
      <Routes>
        <Route path="/" element={<Home />} />
        <Route path="/profiles" element={<Profiles />} />
        <Route path="/profiles/:groupSlug" element={<GroupProfile />} />
        <Route path="/profiles/:groupSlug/members/:memberSlug" element={<MemberProfile />} />
        <Route path="/news" element={<News />} />
        <Route path="/news/:id" element={<NewsDetail />} />
        <Route path="/events" element={<Events />} />
        <Route path="/events/:id" element={<EventDetail />} />
        <Route path="/schedules" element={<Schedules />} />
        <Route path="/schedules/:year/:id" element={<ScheduleDetail />} />
        <Route path="/releases" element={<Releases />} />
        <Route path="/releases/:id" element={<ReleaseDetail />} />
        <Route path="*" element={
          <GlassPanel>
            <h1>Página no encontrada</h1>
            <Link to="/">Volver al inicio</Link>
          </GlassPanel>
        } />
      </Routes>
    </Layout>
  </BrowserRouter>;
}
