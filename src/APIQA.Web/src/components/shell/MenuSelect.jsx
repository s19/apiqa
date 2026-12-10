import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';

export default function MenuSelect({ value, onChange, options, disabled = false, ariaLabel, className = '' }) {
  const [open, setOpen] = useState(false);
  const [box, setBox] = useState(null);
  const rootRef = useRef(null);
  const menuRef = useRef(null);
  const selected = options.find((item) => item.value === value);

  useEffect(() => {
    if (!open) return undefined;
    const place = () => {
      const rect = rootRef.current?.getBoundingClientRect();
      if (!rect) return;
      const width = Math.max(rect.width, 208);
      const left = Math.min(Math.max(8, rect.left), window.innerWidth - width - 8);
      setBox({ top: rect.bottom + 8, left, width });
    };
    place();
    const onPointer = (event) => {
      if (rootRef.current?.contains(event.target) || menuRef.current?.contains(event.target)) return;
      setOpen(false);
    };
    const onKey = (event) => {
      if (event.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    window.addEventListener('resize', place);
    window.addEventListener('scroll', place, true);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
      window.removeEventListener('resize', place);
      window.removeEventListener('scroll', place, true);
    };
  }, [open]);

  return (
    <div className={`menu-select${className ? ` ${className}` : ''}`} ref={rootRef}>
      <button
        type="button"
        className="language-switcher-btn menu-select-btn"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-label={ariaLabel}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
      >
        {selected?.label || '—'}
      </button>
      {open && box && createPortal(
        <ul
          ref={menuRef}
          className="language-switcher-menu menu-select-menu"
          role="listbox"
          aria-label={ariaLabel}
          style={{ top: box.top, left: box.left, width: box.width }}
        >
          {options.map((item) => (
            <li key={item.value || 'empty'}>
              <button
                type="button"
                role="option"
                aria-selected={item.value === value}
                className={item.value === value ? 'active' : ''}
                onClick={() => {
                  onChange(item.value);
                  setOpen(false);
                }}
              >
                {item.label}
              </button>
            </li>
          ))}
        </ul>,
        document.body
      )}
    </div>
  );
}
