/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx}'],
  theme: {
    extend: {
      fontFamily: { sans: ['Inter', 'system-ui', 'sans-serif'] },
      colors: {
        navy: {
          950: '#07122C',
          900: '#0A1B3A',
          800: '#0C2348',
          700: '#14356A',
          600: '#1B4A8C'
        },
        gold: {
          400: '#E8C547',
          500: '#D4A017',
          600: '#B8860B'
        },
        page: '#F3F6FB',
        ink: '#1B2A4A'
      },
      boxShadow: {
        card: '0 8px 24px rgba(15, 40, 80, 0.06)'
      }
    }
  },
  plugins: []
};
