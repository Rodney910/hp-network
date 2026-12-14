import { useEffect, useLayoutEffect, useRef, useState } from "react";

// Measure from the first slide to include the gap without rounding each slide's width.
function slideOffset(track, index) {
  const slide = track.children[index];
  if (!slide || index === 0) return 0;
  return slide.getBoundingClientRect().left - track.firstElementChild.getBoundingClientRect().left;
}

function nearestSlide(track) {
  const step = slideOffset(track, 1);
  return step > 0 ? Math.round(track.scrollLeft / step) : 0;
}

export default function usePhotoCarousel(photoCount, initialIndex = 0) {
  const trackRef = useRef(null);
  const drag = useRef(null);
  const suppressClick = useRef(false);
  const animationFrame = useRef(0);
  const [index, setIndex] = useState(initialIndex);

  useEffect(() => () => window.cancelAnimationFrame(animationFrame.current), []);

  useLayoutEffect(() => {
    const track = trackRef.current;
    if (!track || initialIndex === 0) return;
    const offset = slideOffset(track, initialIndex);
    if (offset > 0) {
      track.scrollLeft = offset;
      return;
    }
    const frame = window.requestAnimationFrame(() => {
      track.scrollLeft = slideOffset(track, initialIndex);
    });
    return () => window.cancelAnimationFrame(frame);
  }, [initialIndex]);

  function showPhoto(nextIndex) {
    const track = trackRef.current;
    window.cancelAnimationFrame(animationFrame.current);
    track.dataset.settling = "true";
    delete track.dataset.dragging;

    const start = track.scrollLeft;
    const distance = slideOffset(track, nextIndex) - start;
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function finish() {
      track.scrollLeft = slideOffset(track, nextIndex);
      delete track.dataset.settling;
    }

    if (reducedMotion || Math.abs(distance) < 1) {
      finish();
      return;
    }

    const startedAt = performance.now();
    const duration = 360;
    function animate(now) {
      const progress = Math.min((now - startedAt) / duration, 1);
      if (progress === 1) {
        finish();
        return;
      }

      const eased = 1 - (1 - progress) ** 3;
      track.scrollLeft = start + distance * eased;
      animationFrame.current = window.requestAnimationFrame(animate);
    }

    animationFrame.current = window.requestAnimationFrame(animate);
  }

  function startDrag(event) {
    if (photoCount <= 1 || event.button !== 0 || event.target.closest("video, iframe")) return;
    const track = event.currentTarget;
    suppressClick.current = false;
    window.cancelAnimationFrame(animationFrame.current);
    delete track.dataset.settling;
    if (event.pointerType !== "mouse") return;

    drag.current = {
      pointerId: event.pointerId, x: event.clientX, left: track.scrollLeft,
      index: nearestSlide(track), moved: false,
    };
  }

  function moveDrag(event) {
    const start = drag.current;
    if (start?.pointerId !== event.pointerId) return;
    const track = event.currentTarget;
    const distance = start.x - event.clientX;
    if (!start.moved) {
      if ((event.buttons & 1) === 0) {
        drag.current = null;
        return;
      }
      if (Math.abs(distance) < 7) return;
      start.moved = true;
      suppressClick.current = true;
      track.dataset.dragging = "true";
      track.setPointerCapture(event.pointerId);
    }
    track.scrollLeft = start.left + distance;
  }

  function finishDrag(event) {
    const start = drag.current;
    if (start?.pointerId !== event.pointerId) return;
    drag.current = null;
    if (!start.moved) return;
    const distance = start.x - event.clientX;
    const offset = event.type === "pointerup" && Math.abs(distance) >= 36 ? Math.sign(distance) : 0;
    showPhoto(Math.max(0, Math.min(photoCount - 1, start.index + offset)));
  }

  function updateIndex({ currentTarget: track }) {
    setIndex(Math.max(0, Math.min(photoCount - 1, nearestSlide(track))));
  }

  const trackProps = {
    ref: trackRef,
    onClickCapture: (event) => {
      if (!suppressClick.current || event.detail === 0) return;
      suppressClick.current = false;
      event.preventDefault();
      event.stopPropagation();
    },
    onScroll: updateIndex,
    onPointerDown: startDrag,
    onPointerMove: moveDrag,
    onPointerUp: finishDrag,
    onPointerCancel: finishDrag,
    onLostPointerCapture: finishDrag,
  };

  return { index, showPhoto, trackProps };
}
