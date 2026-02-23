function SectionHeader({ title, subtitle }) {
  return (
    <div className="mb-10">
      <h2 className="font-orbitron text-2xl font-bold tracking-wide text-slate-800">
        {title}
      </h2>

      {subtitle && (
        <p className="text-slate-500 mt-2 text-sm">
          {subtitle}
        </p>
      )}

      <div className="mt-4 h-px bg-gradient-to-r from-indigo-500/40 to-transparent" />
    </div>
  );
}

export default SectionHeader;
