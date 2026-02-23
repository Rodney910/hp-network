function GlassPanel({ children }) {
  return (
    <div
      className="
        backdrop-blur-[22px]
        bg-white/60
        border border-white/80
        rounded-2xl
        shadow-[0_8px_30px_rgba(99,102,241,0.15)]
        p-6
        transition-all
        duration-300
      "
    >
      {children}
    </div>
  );
}

export default GlassPanel;
