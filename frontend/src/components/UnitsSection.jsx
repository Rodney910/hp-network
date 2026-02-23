import { Link } from "react-router-dom";
import { groups } from "../config/groups.config";

function UnitsSection() {
  return (
    <div>
      {/* Header */}
      <div className="mb-10">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <svg
              xmlns="http://www.w3.org/2000/svg"
              fill="none"
              viewBox="0 0 24 24"
              strokeWidth={1.5}
              stroke="currentColor"
              className="w-8 h-8 text-indigo-800 drop-shadow-[0_0_8px_rgba(6,182,212,0.8)]"
            >
              <path strokeLinecap="round" strokeLinejoin="round" d="M18 18.72a9.094 9.094 0 0 0 3.741-.479 3 3 0 0 0-4.682-2.72m.94 3.198.001.031c0 .225-.012.447-.037.666A11.944 11.944 0 0 1 12 21c-2.17 0-4.207-.576-5.963-1.584A6.062 6.062 0 0 1 6 18.719m12 0a5.971 5.971 0 0 0-.941-3.197m0 0A5.995 5.995 0 0 0 12 12.75a5.995 5.995 0 0 0-5.058 2.772m0 0a3 3 0 0 0-4.681 2.72 8.986 8.986 0 0 0 3.74.477m.94-3.197a5.971 5.971 0 0 0-.94 3.197M15 6.75a3 3 0 1 1-6 0 3 3 0 0 1 6 0Zm6 3a2.25 2.25 0 1 1-4.5 0 2.25 2.25 0 0 1 4.5 0Zm-13.5 0a2.25 2.25 0 1 1-4.5 0 2.25 2.25 0 0 1 4.5 0Z" />
            </svg>
            <h2 className="font-orbitron text-2xl font-bold tracking-widest">
              UNITS
            </h2>
          </div>
        </div>

        <div className="mt-4 h-px w-full bg-gradient-to-r from-gray-400 to-gray-400" />
      </div>

      <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
        {groups.map((group) => (
          <Link
            key={group.id}
            to={`/groups/${group.slug}`}
            className="
              block group relative
              backdrop-blur-xl
              bg-white/5
              border border-white/70 /* Mejora: Borde más sutil para el cristal */
              rounded-2xl
              transition-all duration-300
              shadow-md dark:shadow-none
              hover:-translate-y-1
            "
            style={{
              "--card-glow": group.glow,
              boxShadow: "0 10px 30px rgba(0,0,0,0.08)"
            }}
          >
            {/* Imagen Container */}
            <div className="relative rounded-t-2xl isolate h-48 overflow-hidden bg-transparent">

              {/* Fondo blur */}
              <div className="absolute inset-0 pointer-events-none z-0">
                <img
                  src={group.img}
                  alt=""
                  className="w-full h-full object-cover blur-2xl opacity-90 scale-110"
                  draggable="false"
                />
              </div>

              {/* Overlay de color */}
              <div
                className={`
                  absolute inset-0 z-10 opacity-0
                  group-hover:opacity-100
                  transition-opacity duration-500
                  bg-gradient-to-br ${group.color}
                  mix-blend-overlay
                `}
              />

              {/* Imagen real */}
              <div className="relative z-20 flex items-center justify-center h-full px-4">
                <img
                  src={group.img}
                  alt={group.name}
                  className="max-h-full w-auto object-contain object-center select-none transition-transform duration-500 group-hover:scale-105" /* Mejora: Ligero zoom a la idol/grupo en hover */
                  draggable="false"
                />
              </div>

              {/* Línea de color superior */}
              <div
                className={`
                  absolute bottom-0 left-0 w-full h-[4px]
                  bg-gradient-to-r ${group.color}
                  z-30
                `}
              />
            </div>

            {/* Bloque inferior */}
            <div className="p-5 relative z-10">
              <h3
                className={`
                  text-xl font-bold font-orbitron
                  text-slate-800
                  transition-colors duration-300
                  group-hover:text-transparent
                  group-hover:bg-clip-text
                  group-hover:bg-gradient-to-r
                  ${group.color}
                `}
              >
                {group.name}
              </h3>

              {/* Corrección: text:md en lugar de text-xm */}
              <p className="text-base text-[#5a5e66] font-mono mt-1 mb-3 uppercase tracking-wider">
                {group.desc}
              </p>

              {/* Mejora: Botón con color dinámico y animación de flecha */}
              <div className="
                flex items-center gap-1
                text-xs font-bold
                opacity-0 group-hover:opacity-100
                transition-all duration-300
                transform translate-y-2 group-hover:translate-y-0
              ">
                <span className={`bg-clip-text text-transparent bg-gradient-to-r ${group.color}`}>
                  VER PERFIL
                </span>
                <span className={`text-transparent bg-clip-text bg-gradient-to-r ${group.color} transition-transform duration-300 group-hover:translate-x-1`}>
                  →
                </span>
              </div>
            </div>

            {/* Glow exterior */}
            <div className="
              pointer-events-none absolute inset-0 rounded-2xl
              transition-all duration-300 opacity-0 group-hover:opacity-100
              shadow-[0_0_40px_var(--card-glow)] /* Mejora: Añadí control de opacidad al glow para que no se sature si está siempre activo */
            " />
          </Link>
        ))}
      </div>
    </div>
  );
}

export default UnitsSection;