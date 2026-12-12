import { BrowserRouter, Routes, Route } from "react-router-dom";
import Layout from "./layout/Layout";
import Home from "./pages/Home";
import Profiles from "./pages/Profiles";
import GroupProfile from "./pages/GroupProfile";
import MemberProfile from "./pages/MemberProfile";
import News from "./pages/News";
import NewsDetail from "./pages/NewsDetail";
import Events from "./pages/Events";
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
        <Route path="/schedules" element={<Schedules />} />
        <Route path="/schedules/:year/:id" element={<ScheduleDetail />} />
        <Route path="/releases" element={<Releases />} />
        <Route path="/releases/:id" element={<ReleaseDetail />} />
      </Routes>
    </Layout>
  </BrowserRouter>;
}
