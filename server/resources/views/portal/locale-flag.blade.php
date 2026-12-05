<svg class="locale-flag" width="30" height="20" viewBox="0 0 30 20" aria-hidden="true" focusable="false">
    <path fill="#fff" d="M0 0h30v20H0z"/>
    @if($locale === 'ru')
        <path fill="#0039a6" d="M0 6.667h30v6.666H0z"/>
        <path fill="#d52b1e" d="M0 13.333h30V20H0z"/>
    @else
        <path fill="#b31942" stroke="#b31942" stroke-width="1.5385" d="M0 .7692h30m-30 3.0769h30m-30 3.0769h30m-30 3.077h30m-30 3.0769h30m-30 3.0769h30m-30 3.077h30"/>
        <path fill="#0a3161" d="M0 0h12v10.769H0z"/>
        @for($row = 0; $row < 9; $row++)
            @for($column = 0; $column < ($row % 2 ? 5 : 6); $column++)
                <path fill="#fff" transform="translate({{ $column * 2 + ($row % 2 ? 2 : 1) }} {{ $row * 1.08 + 1.06 }})" d="M0-.48.113-.156.457-.148.183.06.282.388 0 .193-.282.388-.183.06-.457-.148-.113-.156Z"/>
            @endfor
        @endfor
    @endif
</svg>
