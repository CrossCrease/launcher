<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <meta name="color-scheme" content="dark">
    <title>{{ $title ?? 'CrossCrease' }} · CrossCrease</title>
    <link rel="icon" href="{{ route('brand', 'crosscrease.ico') }}">
    @livewireStyles
    @vite(['resources/sass/main.scss', 'resources/js/app.js'])
</head>
<body x-data="shell" :class="{ 'friends-closed': !friendsOpen }" @keydown.window="key($event)">
    @php($me = \App\Support\CrossCreaseNet::id())
    <header class="topbar">
        <a href="{{ route('library') }}" wire:navigate class="brand" aria-label="CrossCrease library">
            <img src="{{ route('brand', 'crosscrease-wordmark.png') }}" alt="CrossCrease" class="brand-mark">
            <span class="brand-version">web {{ \App\Support\Launcher::VERSION }}</span>
        </a>
        <nav class="tabs" aria-label="Pages">
            @foreach (['library' => 'Library', 'online' => 'Online', 'stats' => 'Stats', 'leaderboards' => 'Leaderboards'] as $route => $label)
                <a href="{{ route($route) }}" wire:navigate wire:current.exact="is-current" class="tab">{{ $label }}</a>
            @endforeach
        </nav>
        <div class="topbar-right">
            <button class="palette-hint" type="button" @click="$dispatch('open-palette')" title="Find a game, player or page">
                <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="9" cy="9" r="5.5"/><path d="m13 13 4 4"/></svg>
                <span>Search</span><kbd>Ctrl K</kbd>
            </button>
            @if ($me)
                <a class="id-chip" href="{{ route('stats') }}" wire:navigate title="Your stats">
                    <x-avatar :id="$me['id']" :name="$me['name']" size="26" />
                    <span>{{ $me['name'] }}</span>
                </a>
            @else
                <span class="id-chip is-guest" title="Join CrossCreaseNet in the desktop launcher">
                    <img src="{{ route('brand', 'crosscrease-cc-logo.png') }}" alt="" class="cc-mark">
                    <span>Not on CrossCreaseNet</span>
                </span>
            @endif
            <button class="round-button" :class="{ 'is-on': friendsOpen }" type="button" @click="friendsOpen = !friendsOpen" title="Friends (F)" aria-label="Friends">
                <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="9" cy="8" r="3.5"/><path d="M2.5 19c.8-3.4 3.4-5.2 6.5-5.2s5.7 1.8 6.5 5.2"/><circle cx="17" cy="9" r="2.8"/><path d="M16.5 13.9c2.6.1 4.4 1.7 5 4.6"/></svg>
            </button>
            <a class="round-button" href="{{ route('settings') }}" wire:navigate title="Settings" aria-label="Settings">
                <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="3"/><path d="M12 2.8v2.4M12 18.8v2.4M2.8 12h2.4M18.8 12h2.4M5.5 5.5l1.7 1.7M16.8 16.8l1.7 1.7M5.5 18.5l1.7-1.7M16.8 7.2l1.7-1.7"/></svg>
            </a>
        </div>
    </header>

    <div class="frame">
        <main class="page" id="page">
            {{ $slot }}
        </main>
        @persist('friends')
            <aside class="friends" aria-label="Friends" x-show="friendsOpen" x-transition.opacity.duration.150ms>
                <livewire:friends-panel />
            </aside>
        @endpersist
    </div>

    @persist('palette')
        <livewire:palette />
    @endpersist

    <div class="toast-stack" x-data="toasts" @toast.window="push($event.detail)">
        <template x-for="t in items" :key="t.id">
            <div class="toast" :class="'is-' + t.kind" x-transition x-text="t.text"></div>
        </template>
    </div>
    @livewireScriptConfig
</body>
</html>
