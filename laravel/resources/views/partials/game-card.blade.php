@php
    $total = max(1, array_sum($game['coverage']));
    $server = $game['server'];
@endphp
<button type="button"
        class="game-card is-{{ $game['state'] }} {{ $selected ? 'is-selected' : '' }} {{ $size ?? '' }}"
        style="--accent: {{ $game['accent'] }}"
        wire:key="card-{{ $game['id'] }}"
        wire:click="select('{{ $game['id'] }}')"
        @dblclick="$wire.play('{{ $game['id'] }}')"
        data-game="{{ $game['id'] }}"
        data-card
        title="{{ $game['name'] }} · {{ $game['stateLabel'] }}">
    <span class="game-cover">
        <img src="{{ route('cover', $game['id']) }}" alt="" loading="lazy" decoding="async">
        <span class="game-sheen" aria-hidden="true"></span>
        @if ($game['badge'])
            <img class="game-badge" src="{{ route('profile-asset', explode('/', $game['badge'])) }}" alt="">
        @endif
        <span class="state-pill is-{{ $game['state'] }}">{{ $game['stateLabel'] }}</span>
        @if ($server && $server['playersOnline'] > 0)
            <span class="online-pill"><i></i>{{ $server['playersOnline'] }} online</span>
        @elseif ($game['early'])
            <span class="online-pill is-quiet">Early support</span>
        @endif
    </span>
    <span class="game-meta">
        <span class="game-name">{{ $game['name'] }}</span>
        <span class="game-sub">{{ $game['partner'] ?? $game['system'] }}</span>
        @if ($game['modes'])
            <span class="coverage" title="{{ $game['coverage']['works'] }} modes work, {{ $game['coverage']['partly'] }} partly">
                @foreach (['works', 'partly', 'untested', 'not-yet'] as $s)
                    @if ($game['coverage'][$s])<i class="is-{{ $s }}" style="flex: {{ $game['coverage'][$s] }}"></i>@endif
                @endforeach
            </span>
        @endif
    </span>
</button>
