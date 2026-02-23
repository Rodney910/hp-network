import React from 'react';

function InformationPanel({ data }) {
    if (!data) return null;

    return (
        <div className="sticky top-24 space-y-6">

            <FeedCard
                title="NEWS"
                items={data.news}
                dateKey="date"
                typeAccent={{ text: "text-blue-500", bg: "bg-blue-500" }}
            />

            <FeedCard
                title="EVENTS"
                items={data.events}
                dateKey="date"
                typeAccent={{ text: "text-green-500", bg: "bg-green-500" }}
            />

            <FeedCard
                title="RELEASES"
                items={data.releases}
                dateKey="releaseDate"
                typeAccent={{ text: "text-purple-500", bg: "bg-purple-500" }}
            />

        </div>
    );
}

/* ============================= */
/* FEED CARD                     */
/* ============================= */

function FeedCard({ title, items, dateKey, typeAccent }) {

    const groupColors = {
        "Morning Musume": "text-red-100 bg-red-500",
        "Juice=Juice": "text-purple-100 bg-purple-500",
        "BEYOOOOONDS": "text-green-100 bg-green-500",
        "Hello! Project": "text-blue-100 bg-blue-500",
        "OCHA NORMA": "text-orange-100 bg-orange-500",
    };

    return (
        <div
            className="
        backdrop-blur-xl
        bg-white/5
        border border-white/70
        rounded-2xl
        shadow-[0_8px_30px_rgba(99,102,241,0.15)]
        flex flex-col
        h-[450px]
      "
        >
            {/* Header */}
            <div className="p-6 pb-4">
                <h3 className={`font-orbitron font-bold text-sm tracking-widest ${typeAccent.text}`}>
                    ● {title}
                </h3>
            </div>

            {/* Scroll Area */}
            <div className="flex-1 overflow-y-auto px-3 pb-6 pt-2">

                {items.map((item, index) => (
                    <React.Fragment key={item.id}>

                        {/* Renderizamos el componente correspondiente */}
                        {title === "RELEASES" ? (
                            <ReleaseItem
                                item={item}
                                groupColors={groupColors}
                                typeAccent={typeAccent}
                            />
                        ) : (
                            <DefaultFeedItem
                                item={item}
                                dateKey={dateKey}
                                groupColors={groupColors}
                                typeAccent={typeAccent}
                            />
                        )}

                        {/* Renderizamos tu línea divisoria, EXCEPTO en el último ítem */}
                        {index !== items.length - 1 && (
                            <div className="mt-1 mb-1 w-full border-t border-dashed border-gray-400" />
                        )}

                    </React.Fragment>
                ))}

            </div>
        </div>
    );
}

/* ============================= */
/* RELEASE ITEM                  */
/* ============================= */

function ReleaseItem({ item, groupColors, typeAccent }) {

    return (
        <div
            className="
        group relative
        border border-transparent
        flex gap-4
        py-4 px-2 rounded-lg
        transition-all duration-300
        hover:bg-white/15
        hover:shadow-[0_8px_25px_rgba(0,0,0,0.08)]
        hover:-translate-y-[2px]
        hover:border-white
      "
        >
            {/* Barra lateral tipo */}
            <span
                className={`
        absolute left-[-1px] top-1/2 -translate-y-1/2 w-[4px]
        h-0 opacity-0
        transition-all duration-300 ease-out
        group-hover:h-[70%] group-hover:opacity-100
        rounded-r-md
        ${typeAccent.bg}
    `}
            />

            {/* Cover */}
            <div className="w-[105px] h-[105px] flex-shrink-0 rounded-lg overflow-hidden bg-slate-100">
                <img
                    src={item.coverImageUrl}
                    alt={item.title}
                    className="w-full h-full object-contain transition-transform duration-300"
                />
            </div>

            {/* Content */}
            <div className="flex-1 flex-col justify-between">

                <div className="flex items-center justify-between text-xs text-[#5a5e66]">
                    <span>
                        {new Date(item.releaseDate).toLocaleDateString()}
                    </span>

                    <span className="font-orbitron tracking-widest text-[#5a5e66]">
                        {item.releaseType?.toUpperCase()}
                    </span>
                </div>

                {item.category && (
                    <div className="flex gap-2 mt-1 flex-wrap">
                        {item.category.map(cat => (
                            <span
                                key={cat}
                                className={`inline-block px-2 py-1 rounded-md text-[10px] font-medium ${groupColors[cat] || "text-slate-500 bg-slate-100"}`}
                            >
                                {cat}
                            </span>
                        ))}
                    </div>
                )}

                <p className="text-sm text-slate-800 mt-2 font-medium leading-snug">
                    {item.title}
                </p>

            </div>
        </div>
    );
}

/* ============================= */
/* DEFAULT ITEM                  */
/* ============================= */

function DefaultFeedItem({ item, dateKey, groupColors, typeAccent }) {

    return (
        <div
            className="
        group relative
        border border-transparent
        py-3 px-2 rounded-lg
        transition-all duration-300
        hover:-translate-y-[2px]
        hover:bg-white/15
        hover:shadow-[0_8px_25px_rgba(0,0,0,0.08)]
        hover:border-white
      "
        >
            {/* Barra lateral tipo */}
             <span
                className={`
        absolute left-[-1px] top-1/2 -translate-y-1/2 w-[4px]
        h-0 opacity-0
        transition-all duration-300 ease-out
        group-hover:h-[70%] group-hover:opacity-100
        rounded-r-md
        ${typeAccent.bg}
    `}
            />

            <div className="flex items-start justify-between gap-3">

                <p className="text-xs text-[#5a5e66] whitespace-nowrap">
                    {new Date(item[dateKey]).toLocaleDateString()}
                </p>

                {item.category && (
                    <div className="flex flex-wrap gap-1">
                        {item.category.map(cat => (
                            <span
                                key={cat}
                                className={`inline-block px-2 py-1 rounded-md text-[10px] font-medium ${groupColors[cat] || "text-slate-500 bg-slate-100"}`}
                            >
                                {cat}
                            </span>
                        ))}
                    </div>
                )}
            </div>

            <p className="text-sm text-slate-800 mt-2 leading-snug transition-colors duration-300 group-hover:text-slate-900">
                {item.title}
            </p>
        </div>
    );
}

export default InformationPanel;
