import { Box } from '@mui/material'

/** The navy background with flowing waves. One fixed drawing without blur filters, so it costs almost nothing while scrolling.
 * `dim` keeps it quiet behind pages full of text. */
export function Backdrop({ dim = false }: { dim?: boolean }) {
  return (
    <Box aria-hidden sx={{ position: 'fixed', inset: 0, zIndex: -1, overflow: 'hidden', background: 'linear-gradient(160deg, #0A1240 0%, #050A24 55%, #0A1240 100%)' }}>
      <Box sx={{ position: 'absolute', inset: 0, opacity: dim ? 0.38 : 1 }}>
        <Box sx={{
          position: 'absolute', inset: 0,
          background: 'radial-gradient(48% 46% at 2% 4%, rgba(59,130,246,.55), transparent 70%), radial-gradient(50% 50% at 100% 100%, rgba(109,74,255,.60), transparent 70%), radial-gradient(20% 22% at 88% 92%, rgba(34,211,238,.28), transparent 75%)',
        }} />
        <svg viewBox="0 0 1440 900" preserveAspectRatio="none" width="100%" height="100%" style={{ position: 'absolute', inset: 0 }}>
          <defs>
            <linearGradient id="wave-a" x1="0" y1="0" x2="1" y2="1"><stop stopColor="#2F6BFF" stopOpacity=".95" /><stop offset=".6" stopColor="#6D4AFF" stopOpacity=".7" /><stop offset="1" stopColor="#7C3AED" stopOpacity="0" /></linearGradient>
            <linearGradient id="wave-b" x1="1" y1="1" x2="0" y2="0"><stop stopColor="#7C3AED" stopOpacity=".95" /><stop offset=".45" stopColor="#3B82F6" stopOpacity=".75" /><stop offset="1" stopColor="#1B2A7A" stopOpacity="0" /></linearGradient>
            <linearGradient id="wave-c" x1="0" y1="0" x2="1" y2="0"><stop stopColor="#1A2A80" stopOpacity=".55" /><stop offset="1" stopColor="#101B5C" stopOpacity=".25" /></linearGradient>
            <linearGradient id="wave-line" x1="0" y1="0" x2="1" y2="0"><stop stopColor="#22D3EE" stopOpacity="0" /><stop offset=".7" stopColor="#67E8F9" stopOpacity=".8" /><stop offset="1" stopColor="#8B7BFF" stopOpacity=".2" /></linearGradient>
          </defs>
          <path fill="url(#wave-c)" d="M0 330C260 210 420 520 760 430S1200 170 1440 300V640C1180 560 1010 740 700 700S230 560 0 690Z" />
          <path fill="url(#wave-a)" d="M0 0H620C560 120 430 90 330 180S150 330 0 300Z" />
          <path fill="url(#wave-a)" opacity=".45" d="M0 0H780C690 190 520 130 400 250S170 440 0 400Z" />
          <path fill="url(#wave-b)" opacity=".45" d="M1440 900H560C700 760 860 830 1010 700S1260 480 1440 500Z" />
          <path fill="url(#wave-b)" d="M1440 900H760C880 800 1010 850 1130 750S1310 600 1440 620Z" />
          <path fill="none" stroke="url(#wave-line)" strokeWidth="2.5" d="M760 900C880 800 1010 850 1130 750S1310 600 1440 620" />
        </svg>
      </Box>
    </Box>
  )
}
