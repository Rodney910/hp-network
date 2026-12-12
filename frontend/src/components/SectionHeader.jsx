export default function SectionHeader({ title, subtitle }) {
  return <header className="section-intro">
    <h2>{title}</h2>
    {subtitle && <p>{subtitle}</p>}
  </header>;
}
