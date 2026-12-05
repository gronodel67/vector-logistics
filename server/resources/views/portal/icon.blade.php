<svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.55" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
@switch($icon)
    @case('download')<path d="M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5"/>@break
    @case('production')<path d="M3 20v-9l6-3v4l6-4v4l2-1 1-8h3v17H3Zm4-4h1m3 0h1m4 0h1"/>@break
    @case('station')<rect x="5" y="3" width="14" height="15" rx="3"/><path d="M5 11h14m-9-8v8m-2 7-3 3m11-3 3 3M8 15h1m6 0h1"/>@break
    @case('delivery')<path d="M3 16V6h12v10m0-7h4l3 4v3h-2m-5 0H9m-4 0H3"/><circle cx="7" cy="17" r="2"/><circle cx="18" cy="17" r="2"/>@break
    @case('news')<path d="M3 4v16h18M7 16v-4m4 4V8m4 8v-6m4 6V5"/>@break
    @case('leaderboard')<path d="M3 20v-6h6v6m0 0V9h6v11m0 0v-8h6v8H3ZM12 3v3"/>@break
    @case('help')<path d="M12 6C9 4 6 4 3 5v14c3-1 6-1 9 1 3-2 6-2 9-1V5c-3-1-6-1-9 1Zm0 0v14"/>@break
    @case('forum')<path d="M20 6v8a2 2 0 0 1-2 2h-7l-4 4v-4H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h13a2 2 0 0 1 2 2ZM7 8h9m-9 4h6"/>@break
    @case('account')<circle cx="12" cy="7" r="3.5"/><path d="M4.5 20v-1a7.5 7.5 0 0 1 15 0v1Z"/>@break
    @case('route')<circle cx="5" cy="17" r="2"/><circle cx="19" cy="7" r="2"/><path d="M7 17h8a2.5 2.5 0 0 0 0-5h-6a2.5 2.5 0 0 1 0-5h8"/>@break
@endswitch
</svg>
