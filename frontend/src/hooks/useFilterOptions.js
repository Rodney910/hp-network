import { useEffect, useState } from "react";
import { additionalGroupTags, groups } from "../config/groups.config";
import { getFilterOptions } from "../services/api";

const fallbackOptions = {
  isComplete: false,
  groups: [...groups, ...additionalGroupTags]
    .filter((group) => group.artistId)
    .map((group) => ({
      id: group.artistId,
      name: group.desc || group.name,
      secondaryName: group.name,
      slug: group.slug,
    })),
  members: [],
  releaseNames: [],
  scheduleCategories: [
    { key: "release", label: "RELEASE", types: ["RELEASE"] },
    {
      key: "event",
      label: "EVENT",
      types: ["CONCERT", "EVENT", "STAGE", "STREAM"],
    },
    {
      key: "media",
      label: "MEDIA",
      types: ["TV", "RADIO", "MAGAZINE", "WEB"],
    },
    {
      key: "anniversary",
      label: "ANNIVERSARY",
      types: ["BIRTHDAY", "ANNIVERSARY"],
    },
    { key: "other", label: "OTHER", types: ["OTHER"] },
    { key: "ticket", label: "TICKET", types: ["TICKET"] },
  ],
  releaseGenres: [
    { value: "", label: "All types" },
    { value: "single", label: "Single" },
    { value: "album", label: "Album" },
    { value: "ep", label: "EP" },
    { value: "video", label: "Video" },
    { value: "distribution", label: "Digital" },
    { value: "photoBook", label: "Photo book" },
    { value: "book", label: "Book" },
  ],
};

let cachedOptions;
let pendingRequest;

function useFilterOptions() {
  const [options, setOptions] = useState(cachedOptions ?? fallbackOptions);

  useEffect(() => {
    let active = true;

    if (!pendingRequest) {
      pendingRequest = getFilterOptions()
        .then((response) => {
          cachedOptions = response;
          return response;
        })
        .catch(() => {
          pendingRequest = null;
          return fallbackOptions;
        });
    }

    pendingRequest.then((response) => {
      if (active) setOptions(response);
    });

    return () => {
      active = false;
    };
  }, []);

  return options;
}

export default useFilterOptions;
