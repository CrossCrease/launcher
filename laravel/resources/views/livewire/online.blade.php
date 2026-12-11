@php use App\Support\Fmt; use App\Livewire\Online; @endphp
<div class="page-wrap" wire:poll.10s.visible>
    <header class="band">
        <div>
            <h1>Online</h1>
            <p>Live from the CrossCrease servers</p>
        </div>
        <div class="chips">
            <button class="chip {{ $game === '' ? 'is-on' : '' }}" wire:click="$set('game', '')">All games</button>
            @foreach ($allServers as $id => $s)
                <button class="chip {{ $game === $id ? 'is-on' : '' }}" style="--accent: {{ \App\Support\Library::game($id)['accent'] ?? '#27C9B3' }}" wire:click="$set('game', '{{ $id }}')">{{ Online::gameName($id) }}</button>
            @endforeach
        </div>
    </header>

    @if ($error)<p class="notice">{{ $error }}</p>@endif

    <div class="server-row">
        @foreach ($servers as $id => $s)
            <a class="server-tile" style="--accent: {{ \App\Support\Library::game($id)['accent'] ?? '#27C9B3' }}" href="{{ route('library', ['game' => $id]) }}" wire:navigate>
                <span class="server-name">{{ Online::gameName($id) }}</span>
                <span class="server-state {{ ! empty($s['online']) ? 'is-up' : 'is-down' }}"><i></i>{{ ! empty($s['online']) ? 'Online' : 'Offline' }}</span>
                <span class="server-line">{{ $s['playersOnline'] ?? 0 }} {{ ($s['playersOnline'] ?? 0) === 1 ? 'player' : 'players' }} online · {{ $s['activeGames'] ?? 0 }} games on</span>
                @foreach ($s['facts'] ?? [] as $fact)
                    <span class="server-fact">{{ $fact['label'] ?? '' }}: {{ $fact['value'] ?? '' }}</span>
                @endforeach
            </a>
        @endforeach
    </div>

    <h2 class="section-title">Playing now <span class="count">{{ count($live) }}</span></h2>
    @forelse ($live as $m)
        @php $s = $m['sides'] ?? []; $watch = 'https://crosscrease.com/matches/?game='.$m['game'].'&watch='.$m['game'].':'.rawurlencode($m['id'] ?? ''); @endphp
        <div class="match-row is-live" wire:key="live-{{ $m['id'] ?? $loop->index }}">
            <span class="game-tag" style="--accent: {{ \App\Support\Library::game($m['game'])['accent'] ?? '#27C9B3' }}">{{ Online::gameName($m['game']) }}</span>
            <span class="match-mode">{{ $m['mode'] ?? 'Online' }} · {{ isset($m['period']) ? Fmt::period((int) $m['period']).(isset($m['clock']) ? ' · '.Fmt::clock((int) $m['clock']) : '') : 'Playing '.Fmt::since($m['startedAt'] ?? null) }}</span>
            <span class="match-team is-home">{{ $s[0]['team'] ?? 'Home' }} <small>{{ implode(', ', array_filter($s[0]['players'] ?? [], 'is_string')) }}</small></span>
            <span class="match-score">{{ $s[0]['score'] ?? '–' }} : {{ $s[1]['score'] ?? '–' }}</span>
            <span class="match-team">{{ $s[1]['team'] ?? 'Away' }} <small>{{ implode(', ', array_filter($s[1]['players'] ?? [], 'is_string')) }}</small></span>
            @if (! empty($m['rink']))
                <a class="button is-small is-recording" href="{{ $watch }}" target="_blank" rel="noopener"><i class="rec-dot"></i>Watch live rink</a>
            @endif
        </div>
    @empty
        <p class="empty-line">No game is being played right now.</p>
    @endforelse

    <h2 class="section-title">Looking for a game <span class="count">{{ count($searching) }}</span></h2>
    @forelse ($searching as $l)
        <div class="match-row">
            <span class="game-tag" style="--accent: {{ \App\Support\Library::game($l['game'])['accent'] ?? '#27C9B3' }}">{{ Online::gameName($l['game']) }}</span>
            <span class="match-mode">{{ $l['mode'] ?? 'Online Versus' }}</span>
            <span class="people">
                @foreach (array_filter($l['players'] ?? [], 'is_string') as $p)
                    <a class="person-chip" href="{{ route('stats', ['game' => $l['game'], 'player' => $p]) }}" wire:navigate><x-avatar :name="$p" size="22" />{{ $p }}</a>
                @endforeach
            </span>
            <span class="muted">Waiting {{ Fmt::since($l['since'] ?? null) }}</span>
        </div>
    @empty
        <p class="empty-line">Nobody is waiting for a game. Start one and others see it here.</p>
    @endforelse

    <h2 class="section-title">Latest results</h2>
    <div class="results">
        @foreach ($results as $r)
            @php $s = $r['sides'] ?? []; @endphp
            <div class="result-row" wire:key="r-{{ $r['id'] ?? $loop->index }}">
                <span class="game-tag" style="--accent: {{ \App\Support\Library::game($r['game'] ?? '')['accent'] ?? '#27C9B3' }}">{{ Online::gameName($r['game'] ?? '') }}</span>
                <span class="match-team is-home {{ ! empty($s[0]['winner']) || (($s[0]['score'] ?? 0) > ($s[1]['score'] ?? 0)) ? 'is-winner' : '' }}">{{ $s[0]['team'] ?? '?' }}
                    <small>@foreach (array_filter($s[0]['players'] ?? [], 'is_string') as $p)<a href="{{ route('stats', ['game' => $r['game'], 'player' => $p]) }}" wire:navigate>{{ $p }}</a> @endforeach</small></span>
                <span class="match-score">{{ $s[0]['score'] ?? '–' }} : {{ $s[1]['score'] ?? '–' }}</span>
                <span class="match-team {{ ! empty($s[1]['winner']) || (($s[1]['score'] ?? 0) > ($s[0]['score'] ?? 0)) ? 'is-winner' : '' }}">{{ $s[1]['team'] ?? '?' }}
                    <small>@foreach (array_filter($s[1]['players'] ?? [], 'is_string') as $p)<a href="{{ route('stats', ['game' => $r['game'], 'player' => $p]) }}" wire:navigate>{{ $p }}</a> @endforeach</small></span>
                <span class="muted result-when">{{ $r['mode'] ?? '' }}{{ ! empty($r['shootout']) ? ' · SO' : (! empty($r['overtime']) ? ' · OT' : '') }}{{ ($r['outcome'] ?? '') === 'forfeit' ? ' · forfeit' : '' }} · {{ Fmt::ago($r['endedAt'] ?? $r['startedAt'] ?? null) }}</span>
            </div>
        @endforeach
    </div>
    @if ($more)
        <button class="button is-wide" wire:click="more" wire:loading.attr="disabled">Show more results</button>
    @endif
</div>
