import { useEffect, useState } from "react";
import { getHome } from "../services/api";
import HeroBanner from "../components/HeroBanner";
import UnitsSection from "../components/UnitsSection";
import InformationPanel from "../components/InformationPanel";

function Home() {
  const [data, setData] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);

  useEffect(() => {
    getHome()
      .then(res => {
        setData(res);
        setLoading(false);
      })
      .catch(err => {
        console.error(err);
        setError("Error loading data");
        setLoading(false);
      });
  }, []);

  return (
    <div className="animate-fade-in transition-all duration-500">
      
      {/* 1. Estos componentes se renderizan AL INSTANTE */}
      <HeroBanner />

      {/* 2. Breakpoints mejorados: añadimos 'lg' para laptops */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-8 md:gap-10">

        <div className="lg:col-span-7 xl:col-span-8">
          <UnitsSection />
        </div>

        <div className="lg:col-span-5 xl:col-span-4">
          
          {/* 3. Manejo de estados (Loading / Error / Success) específico para esta sección */}
          {loading ? (
            // Skeleton Loader estilo Glassmorphism
            <div className="h-[450px] w-full rounded-2xl backdrop-blur-xl bg-white/5 border border-white/10 flex flex-col items-center justify-center space-y-4">
               <span className="relative flex h-5 w-5">
                  <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-cyan-400 opacity-75"></span>
                  <span className="relative inline-flex rounded-full h-5 w-5 bg-cyan-500"></span>
               </span>
               <span className="font-orbitron tracking-widest text-xs text-cyan-500 animate-pulse">
                 SYNCING DATA...
               </span>
            </div>
          ) : error ? (
            // Error State estilizado
            <div className="h-[450px] w-full rounded-2xl backdrop-blur-xl bg-red-500/10 border border-red-500/20 flex items-center justify-center p-6 text-center">
               <p className="font-mono text-sm text-red-400">
                 [!] CONEXIÓN INTERRUMPIDA
                 <br />
                 <span className="text-xs text-slate-500 mt-2 block">Intenta recargar la página</span>
               </p>
            </div>
          ) : (
            // Renderizado exitoso
            <InformationPanel data={data} />
          )}

        </div>

      </div>

    </div>
  );
}

export default Home;