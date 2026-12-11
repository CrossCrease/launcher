@php use App\Support\CrossCreaseNet; @endphp
<div class="friends-inner" wire:poll.15s.visible x-data="hovercard">
    <div class="friends-head">
        <h2>Friends</h2>
        <p>{{ $me ? count($online).' of '.(count($online) + count($offline)).' friends online' : 'CrossCreaseNet' }}</p>
    </div>

    @if (! $me)
        <div class="friends-empty">
            <img src="{{ route('brand', 'crosscrease-cc-logo.png') }}" alt="" class="cc-big">
            <p>Join CrossCreaseNet in the CrossCrease launcher to see your friends here: who is online, which game they play and where they are in it.</p>
            <button class="button is-primary" wire:click="openLauncher">Open CrossCrease</button>
        </div>
    @else
        @if ($state['error'])
            <p class="notice">{{ $state['error'] }}</p>
        @endif
        @if ($state['incoming'])
            <a class="requests" href="#" wire:click.prevent="openLauncher" title="Answer in the CrossCrease launcher or any game's F3 panel">
                <span class="badge">{{ count($state['incoming']) }}</span> friend {{ count($state['incoming']) === 1 ? 'request' : 'requests' }} · answer in CrossCrease
            </a>
        @endif
        @foreach (['Online' => $online, 'Offline' => $offline] as $title => $people)
            @if ($people)
                <h3 class="friends-section">{{ $title }} <span>{{ count($people) }}</span></h3>
                <ul class="friend-list">
                    @foreach ($people as $f)
                        @php
                            $text = CrossCreaseNet::statusText($f);
                            $dot = ! $f['online'] ? 'offline' : ($f['status'] === 'launcher' ? 'online' : (in_array($f['status'], ['match', 'versus', 'chel'], true) ? 'busy' : 'game'));
                        @endphp
                        <li class="friend {{ $f['online'] ? '' : 'is-offline' }}" wire:key="f-{{ $f['id'] }}"
                            @mouseenter="show($event.currentTarget, @js(['name' => $f['name'], 'id' => $f['id'], 'text' => $text, 'dot' => $dot, 'links' => $f['links'], 'game' => $f['game']]))"
                            @mouseleave="hide()">
                            <x-avatar :id="$f['id']" :name="$f['name']" size="36" :dot="$dot" />
                            <span class="friend-text">
                                <strong>{{ $f['name'] }}</strong>
                                <small class="is-{{ $dot }}">{{ $text }}</small>
                            </span>
                        </li>
                    @endforeach
                </ul>
            @endif
        @endforeach
        @if (! $online && ! $offline)
            <p class="friends-note">No friends yet. Add them in the CrossCrease launcher or with F3 in any game.</p>
        @endif
    @endif

    {{-- The profile card: the full status line and the player's names in each game. --}}
    <template x-teleport="body">
        <div class="hovercard" x-show="card" x-transition.opacity.duration.120ms :style="pos" @mouseenter="keep()" @mouseleave="hide()">
            <template x-if="card">
                <div>
                    <div class="hovercard-banner" :style="'--hue:' + card.hue"></div>
                    <div class="hovercard-body">
                        <span class="avatar is-big" :style="'--size:64px;--hue:' + card.hue"><span x-text="card.letter"></span><i class="avatar-dot" :class="'is-' + card.dot"></i></span>
                        <strong class="hovercard-name" x-text="card.name"></strong>
                        <span class="muted">CrossCreaseNet · Friend</span>
                        <h4>Right now</h4>
                        <p x-text="card.text"></p>
                        <template x-if="Object.keys(card.links || {}).length">
                            <div>
                                <h4>In games</h4>
                                <ul class="hovercard-links">
                                    <template x-for="(name, game) in card.links" :key="game">
                                        <li><a :href="'{{ route('stats') }}?game=' + game + '&player=' + encodeURIComponent(name)" wire:navigate><span class="game-tag" x-text="game.toUpperCase().replace('NHL', 'NHL ')"></span><span x-text="name"></span></a></li>
                                    </template>
                                </ul>
                            </div>
                        </template>
                    </div>
                </div>
            </template>
        </div>
    </template>
</div>
