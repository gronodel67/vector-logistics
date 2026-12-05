@foreach($nodes as $node)
    @php($children = $node['children'] ?? [])
    @switch($node['type'])
    @case('text'){{ $node['text'] }}@break
    @case('code')<code>{{ $node['text'] }}</code>@break
    @case('image')
        <figure><img src="{{ route($preview ? 'editor.media' : 'content.media', $node['mediaId']) }}" alt="{{ $node['alt'] }}" loading="lazy"><figcaption>{{ $node['alt'] }}</figcaption></figure>
        @break
    @case('table')
        <div class="table-wrap" tabindex="0"><table>@include('content.blocks', ['nodes' => $children])</table></div>
        @break
    @case('link')
        @if(isset($node['url']))
            <a href="{{ $node['url'] }}" rel="noopener noreferrer">@include('content.blocks', ['nodes' => $children])</a>
            <small>({{ $node['host'] }})</small>
        @else
            <a href="{{ route('content.detail', ['locale' => $locale, 'kind' => $node['kind'], 'key' => $node['key']] + request()->only(['ruleset', 'build'])).(empty($node['anchor']) ? '' : '#'.$node['anchor']) }}">@include('content.blocks', ['nodes' => $children])</a>
        @endif
        @break
    @default
        @php($tag = match($node['type']) {
            'heading' => 'h'.max(2, min(6, $node['level'])), 'paragraph' => 'p', 'quote' => 'blockquote',
            'list' => 'ul', 'orderedList' => 'ol', 'item' => 'li', 'strong' => 'strong', 'emphasis' => 'em',
            'table' => 'table', 'tableSection' => 'tbody', 'tableRow' => 'tr', 'tableCell' => ($node['header'] ?? false) ? 'th' : 'td',
            default => 'span'
        })
        <{{ $tag }}@if(isset($node['anchor'])) id="{{ $node['anchor'] }}"@endif @if($tag === 'th')scope="col"@endif>@include('content.blocks', ['nodes' => $children])</{{ $tag }}>
    @endswitch
@endforeach
