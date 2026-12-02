export default function EtcLogo({ className = 'w-9 h-9', variant = 'mark' }) {
  return (
    <span className={`inline-flex items-center justify-center overflow-hidden ${className}`}>
      <img
        src="/itc-logo.png"
        alt="ИТЦ"
        className={variant === 'full' ? 'h-full w-full object-contain' : 'h-full w-full object-cover object-[center_28%]'}
      />
    </span>
  );
}
