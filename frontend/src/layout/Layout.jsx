import { Link, useLocation } from "react-router-dom";
import { useEffect, useState } from "react";

function Layout({ children }) {
  const location = useLocation();
  const [scrolled, setScrolled] = useState(false);

  useEffect(() => {
    const handleScroll = () => {
      setScrolled(window.scrollY > 10);
    };

    window.addEventListener("scroll", handleScroll);
    return () => window.removeEventListener("scroll", handleScroll);
  }, []);

  // Función mejorada para los enlaces (text-sm, focus states y grupo para animaciones)
  const navLink = (path) => {
    const isActive = location.pathname === path;
    return `
      group relative text-sm font-orbitron tracking-widest font-bold
      transition-colors duration-300
      focus:outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 rounded-md px-2 py-1
      ${isActive ? "text-indigo-500" : "text-slate-500 hover:text-indigo-500"}
    `;
  };

  return (
    <>
      {/* Navbar */}
      <nav
        className={`
          fixed top-0 w-full z-50
          transition-all duration-300
          ${scrolled
            ? "backdrop-blur-xl bg-white/5 border-b border-white/60 shadow-[0_8px_30px_rgba(0,0,0,0.05)]" /* Borde más sutil */
            : "bg-transparent"}
        `}
      >
        <div className="max-w-7xl mx-auto">
          <div className="flex justify-between items-center h-20 px-6 md:px-10">

            {/* Logo Mejorado: Ahora es un Link real */}
            <Link to="/" className="flex items-center space-x-3 group outline-none focus-visible:ring-2 focus-visible:ring-indigo-500 rounded-lg p-1">
              <svg
                xmlns="http://www.w3.org/2000/svg"
                fill="none"
                viewBox="0 0 24 24"
                stroke="currentColor"
                className="w-12 h-12 text-indigo-500 transition-transform duration-300 group-hover:scale-110 group-hover:drop-shadow-[0_0_12px_rgba(99,102,241,0.8)]"
              >
                {/* Corrección: fillRule y clipRule */}
                <path fillRule="evenodd" d="M1.5 7.125c0-1.036.84-1.875 1.875-1.875h6c1.036 0 1.875.84 1.875 1.875v3.75c0 1.036-.84 1.875-1.875 1.875h-6A1.875 1.875 0 0 1 1.5 10.875v-3.75Zm12 1.5c0-1.036.84-1.875 1.875-1.875h5.25c1.035 0 1.875.84 1.875 1.875v8.25c0 1.035-.84 1.875-1.875 1.875h-5.25a1.875 1.875 0 0 1-1.875-1.875v-8.25ZM3 16.125c0-1.036.84-1.875 1.875-1.875h5.25c1.036 0 1.875.84 1.875 1.875v2.25c0 1.035-.84 1.875-1.875 1.875h-5.25A1.875 1.875 0 0 1 3 18.375v-2.25Z" clipRule="evenodd" />
              </svg>

              <div className="flex flex-col leading-none">
                <span className="text-xl font-orbitron font-black tracking-tight text-slate-800 group-hover:text-indigo-500 transition-colors">
                  H!P <span className="font-light">NETWORK</span>
                </span>
                <span className="text-[10px] font-orbitron tracking-[0.2em] text-slate-600">
                  FANPAGE DASHBOARD
                </span>
              </div>
            </Link>

            {/* Links Desktop con indicador visual */}
            <div className="hidden md:flex items-center space-x-8">
              {["/", "/news", "/events", "/releases"].map((path) => {
                const labels = {
                  "/": "HOME",
                  "/news": "NEWS",
                  "/events": "EVENTS",
                  "/releases": "RELEASES"
                };
                const isActive = location.pathname === path;

                return (
                  <Link key={path} to={path} className={navLink(path)}>
                    {labels[path]}
                    {/* Línea indicadora de ruta activa y hover */}
                    <span className={`
                      absolute -bottom-1 left-1/2 w-1/2 h-[2px] bg-indigo-500 -translate-x-1/2 transition-all duration-300
                      ${isActive ? "opacity-100 shadow-[0_0_8px_rgba(99,102,241,0.8)]" : "opacity-0 group-hover:opacity-50"}
                    `} />
                  </Link>
                );
              })}
            </div>

          </div>
        </div>
      </nav>

      {/* Spacer ajustado (para que no sume doble espacio con el pt-12 del main) */}
      <div className="h-24 md:h-28" />

      {/* Main container */}
      <main className="relative z-10 pb-16 px-6 md:px-8 max-w-[1280px] mx-auto">
        {children}
      </main>

      {/* Footer Estático (Convertido a JSX) */}
      <footer className="relative z-10 border-t border-white/60 bg-white/5 backdrop-blur-xl mt-12 py-12 text-slate-500 transition-colors" id="footer">
        <div className="max-w-7xl mx-auto px-4 sm:px-6 lg:px-8">
          <div className="flex flex-col md:flex-row justify-between items-center">

            <div className="mb-4 md:mb-0 text-center md:text-left">
              <h2 className="text-2xl font-orbitron font-bold text-transparent bg-clip-text bg-gradient-to-r from-blue-600 to-purple-600 mb-2">
                H!P NETWORK
              </h2>
              <p className="text-xs font-mono opacity-60">DC FACTORY / UP-FRONT GROUP</p>
            </div>

            <div className="text-xs font-mono text-center md:text-right space-y-1">
              <p>&copy; DC FACTORY All Rights Reserved.</p>
              <p>Fanpage Dashboard. Scrap page.</p>
            </div>

          </div>
        </div>
      </footer>

    </>
  );
}

export default Layout;