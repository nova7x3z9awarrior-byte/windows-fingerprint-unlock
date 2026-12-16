interface BrandLogoProps {
  size?: number;
}

export function BrandLogo({ size = 30 }: BrandLogoProps) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 64 64"
      fill="none"
      aria-hidden="true"
      className="shrink-0 block"
    >
      <rect width="64" height="64" rx="14" fill="#0D9488" />
      <path
        d="M32 10L14 17.5V31C14 43.2 21.6 53.5 32 57C42.4 53.5 50 43.2 50 31V17.5L32 10Z"
        stroke="#FFFFFF"
        strokeWidth="3.8"
        strokeLinejoin="round"
      />
      <path
        d="M23.5 30.5C23.5 25.3 27.3 21.2 32 21.2C36.7 21.2 40.5 25.3 40.5 30.5C40.5 35.8 37.8 40.6 33.4 43"
        stroke="#FFFFFF"
        strokeWidth="3.8"
        strokeLinecap="round"
      />
      <path
        d="M32 28.5V37.5"
        stroke="#FFFFFF"
        strokeWidth="4"
        strokeLinecap="round"
      />
    </svg>
  );
}
