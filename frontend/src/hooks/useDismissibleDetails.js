import { useEffect, useRef } from "react";

export default function useDismissibleDetails() {
  const details = useRef(null);

  useEffect(() => {
    const menu = details.current;
    const ownerDocument = menu.ownerDocument;

    function closeOnOutsideClick(event) {
      if (menu.open && !menu.contains(event.target)) {
        menu.open = false;
      }
    }

    ownerDocument.addEventListener("click", closeOnOutsideClick, true);
    return () => ownerDocument.removeEventListener("click", closeOnOutsideClick, true);
  }, []);

  return details;
}
