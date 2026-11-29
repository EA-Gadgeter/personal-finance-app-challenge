import React, { useEffect, useId, useLayoutEffect, useRef } from 'react';

export function FilterPanel({ label, icon, options, value, open, setOpen, onSelect }) {
  const id = useId();
  const wrapper = useRef(null);
  const toggle = useRef(null);
  const selected = useRef(null);

  useLayoutEffect(() => {
    if (open) selected.current?.focus();
  }, [open]);

  useEffect(() => {
    if (!open) return;

    function dismissOutside(event) {
      if (!wrapper.current?.contains(event.target)) setOpen(false);
    }

    document.addEventListener('pointerdown', dismissOutside);
    return () => document.removeEventListener('pointerdown', dismissOutside);
  }, [open, setOpen]);

  function closeAndFocus() {
    setOpen(false);
    toggle.current.focus();
  }

  return (
    <div
      className="filter"
      ref={wrapper}
      onBlur={(event) => {
        if (open && !event.currentTarget.contains(event.relatedTarget)) setOpen(false);
      }}
      onKeyDown={(event) => {
        if (open && event.key === 'Escape') {
          event.preventDefault();
          closeAndFocus();
        }
      }}
    >
      <button
        ref={toggle}
        className="filter-toggle"
        type="button"
        aria-label={label}
        aria-describedby={`${id}-selection`}
        aria-expanded={open}
        aria-controls={id}
        onClick={() => setOpen(!open)}
      >
        <img src={icon} alt="" width="20" height="20" />
      </button>
      <span className="visually-hidden" id={`${id}-selection`}>
        {options.find(([option]) => option === value)?.[1]}
      </span>
      <div className="filter-options" id={id} role="group" aria-label={label} hidden={!open}>
        {options.map(([option, text], index) => (
          <button
            key={option}
            ref={option === value ? selected : null}
            type="button"
            aria-pressed={option === value}
            onClick={() => {
              onSelect(option);
              closeAndFocus();
            }}
            onKeyDown={(event) => {
              if (index === 0 && event.key === 'Tab' && event.shiftKey) {
                event.preventDefault();
                closeAndFocus();
              }
            }}
          >
            {text}
          </button>
        ))}
      </div>
    </div>
  );
}
