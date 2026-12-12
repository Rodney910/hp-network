import { useEffect, useState } from "react";

function useDetail(loader, primaryId, secondaryId) {
  const key = JSON.stringify([primaryId, secondaryId]);
  const [result, setResult] = useState({
    key: "",
    loader: null,
    data: null,
    error: "",
  });

  useEffect(() => {
    if (!primaryId || (secondaryId !== undefined && !secondaryId)) return;

    const controller = new AbortController();
    const requestPromise =
      secondaryId === undefined
        ? loader(primaryId, controller.signal)
        : loader(primaryId, secondaryId, controller.signal);

    requestPromise
      .then((data) => {
        if (!controller.signal.aborted) setResult({ key, loader, data, error: "" });
      })
      .catch((requestError) => {
        if (!controller.signal.aborted && requestError.name !== "AbortError") {
          setResult({
            key,
            loader,
            data: null,
            error: "Could not load this record.",
          });
        }
      });

    return () => controller.abort();
  }, [key, loader, primaryId, secondaryId]);

  const current = result.loader === loader && result.key === key ? result : null;
  const data = current?.data ??
    (secondaryId === undefined ? loader.peek?.(primaryId) : loader.peek?.(primaryId, secondaryId)) ??
    null;

  return { data, error: data ? "" : current?.error ?? "", loading: !data && !current };
}

export default useDetail;
