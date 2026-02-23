function HeroBanner() {
  return (
    <section className="relative h-[450px] rounded-3xl overflow-hidden mb-20 border border-white/20 backdrop-blur-md bg-white/5 shadow-[0_20px_60px_rgba(99,102,241,0.15)] group">

      {/* Imagen de fondo encapsulada (evita bordes rotos en la animación) */}
      <div className="absolute inset-0 z-0 overflow-hidden rounded-3xl pointer-events-none">
        <div
          className="absolute inset-0 bg-cover bg-center animate-hero-pan scale-110"
          style={{
            backgroundImage: "url(https://wallpapercave.com/wp/wp4601292.jpg)"
          }}
        />
      </div>

      {/* Overlays estructurados para máxima legibilidad */}
      {/* 1. Gradiente lateral principal */}
      <div className="absolute inset-0 z-0 bg-gradient-to-r from-indigo-900/90 via-indigo-800/50 to-transparent mix-blend-multiply" />
      {/* 2. Gradiente inferior (protege el texto si la imagen es muy clara abajo) */}
      <div className="absolute inset-0 z-0 bg-gradient-to-t from-slate-900/80 via-transparent to-transparent" />

      {/* Glow ambiental sutil */}
      <div className="absolute -top-40 -left-40 w-[600px] h-[600px] bg-indigo-500/30 blur-[120px] pointer-events-none z-0" />

      {/* Contenido */}
      <div className="relative z-10 h-full flex flex-col justify-end px-10 pb-10">

        {/* Corrección Semántica: Un solo H1 con spans internos */}
        <h1 className="font-orbitron text-4xl md:text-5xl lg:text-6xl font-black leading-tight tracking-tight drop-shadow-[0_0_12px_rgba(255,255,255,0.25)]">
          <span className="block text-white">HELLO! PROJECT</span>
          <span className="block text-cyan-300 drop-shadow-[0_0_18px_rgba(34,211,238,0.6)]">
            NETWORK
          </span>
        </h1>

        {/* Corrección del ancho (max-w-md) y fondo tipo cristal para resaltar */}
        <p className="text-indigo-100/90 mt-5 max-w-md text-sm md:text-base leading-relaxed backdrop-blur-sm bg-black/10 p-3 rounded-lg border border-white/10">
          Hub estructurado de información reconstruida bajo una identidad
          visual independiente.
        </p>

        <div className="flex flex-wrap gap-4 mt-8">
          <button className="px-8 py-3.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 transition-all duration-300 font-orbitron tracking-widest text-xs font-bold text-white shadow-[0_0_20px_rgba(79,70,229,0.4)] hover:shadow-[0_0_30px_rgba(79,70,229,0.7)] hover:-translate-y-1">
            EXPLORE UNITS
          </button>

          {/* Botón secundario con efecto glassmorphism */}
          <button className="px-8 py-3.5 rounded-lg border border-white/30 backdrop-blur-md bg-white/5 hover:bg-white/15 transition-all duration-300 font-orbitron tracking-widest text-xs font-bold text-white hover:-translate-y-1">
            LATEST NEWS
          </button>
        </div>
      </div>
    </section>
  );
}

export default HeroBanner;