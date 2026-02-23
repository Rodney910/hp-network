import { BrowserRouter, Routes, Route } from "react-router-dom";
import Layout from "./layout/Layout";
import Home from "./pages/Home";
import News from "./pages/News";
import Events from "./pages/Events";
import Releases from "./pages/Releases";

function App() {
  return (
    <>
      {/* Aurora global */}
      <div className="aurora-wrapper">
        <div className="aurora-bg" />
      </div>

      <BrowserRouter>
        <div className="relative z-10">
          <Layout>
            <Routes>
              <Route path="/" element={<Home />} />
              <Route path="/news" element={<News />} />
              <Route path="/events" element={<Events />} />
              <Route path="/releases" element={<Releases />} />
            </Routes>
          </Layout>
        </div>
      </BrowserRouter>
    </>
  );
}

export default App;