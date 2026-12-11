<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 375" width="300" height="375">
  <defs>
    <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="{{ $game['accent'] }}"/>
      <stop offset="1" stop-color="#0b1220"/>
    </linearGradient>
  </defs>
  <rect width="300" height="375" fill="url(#g)"/>
  <g fill="none" stroke="#ffffff" stroke-opacity=".08" stroke-width="2">
    <circle cx="150" cy="190" r="70"/><line x1="0" y1="190" x2="300" y2="190"/>
  </g>
  <text x="150" y="205" text-anchor="middle" font-family="Segoe UI, sans-serif" font-weight="800" font-size="54" fill="#ffffff">{{ $game['name'] }}</text>
  <text x="150" y="240" text-anchor="middle" font-family="Segoe UI, sans-serif" font-size="16" fill="#ffffff" fill-opacity=".6">{{ $game['system'] }}</text>
</svg>
