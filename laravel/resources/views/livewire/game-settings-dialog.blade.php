<div>
    @if ($g)
        <div class="dialog-backdrop" wire:click.self="close" x-data @keydown.escape.window="$wire.close()" wire:key="gs-{{ $g['id'] }}">
            <section class="dialog game-settings" role="dialog" aria-modal="true" aria-labelledby="gs-title" style="--accent: {{ $g['accent'] }}">
                <header class="dialog-head">
                    <img class="dialog-cover" src="{{ route('cover', $g['id']) }}" alt="">
                    <div>
                        <h2 id="gs-title">{{ $g['name'] }}</h2>
                        <p class="muted">Game settings · {{ $g['stateLabel'] }}</p>
                    </div>
                    <button type="button" class="round-button dialog-close" wire:click="close" aria-label="Close">
                        <svg viewBox="0 0 20 20" aria-hidden="true"><path d="m5 5 10 10M15 5 5 15"/></svg>
                    </button>
                </header>

                <div class="dialog-body">
                    <nav class="settings-menu" aria-label="Settings pages">
                        @foreach ($pages as $key => [$title, $detail, $attention])
                            <button type="button" class="{{ $page === $key ? 'is-on' : '' }} {{ $attention ? 'is-attention' : '' }}" wire:click="show('{{ $key }}')">
                                <strong>{{ $title }}</strong>
                                @if ($detail !== '')<small>{{ $detail }}</small>@endif
                            </button>
                        @endforeach
                    </nav>

                    <div class="settings-page">
                        @if ($page === 'play')
                            <h3>Play</h3>
                            <p class="lead">Used every time you press Play, here or in CrossCrease.</p>
                            @foreach (collect($choices)->pluck('problem')->filter()->unique() as $problem)
                                <p class="notice is-amber">{{ $problem }}</p>
                            @endforeach
                            @foreach ($choices as $c)
                                <div class="setting" wire:key="c-{{ $c['id'] }}">
                                    <h4>{{ $c['label'] }}</h4>
                                    <div class="segmented" role="radiogroup" aria-label="{{ $c['label'] }}">
                                        @foreach ($c['options'] as $o)
                                            <button type="button" role="radio" aria-checked="{{ $o['value'] === $c['value'] ? 'true' : 'false' }}"
                                                class="{{ $o['value'] === $c['value'] ? 'is-on' : '' }}"
                                                @if ($c['problem'] || $o['problem']) disabled title="{{ $c['problem'] ?? $o['problem'] }}" @endif
                                                wire:click="choose(@js($c['id']), @js($o['value']))">{{ $o['label'] }}</button>
                                        @endforeach
                                    </div>
                                    @if ($c['description'])<p class="help">{{ $c['description'] }}</p>@endif
                                </div>
                            @endforeach
                            @foreach ($toggles as $t)
                                <div class="setting" wire:key="t-{{ $t['id'] }}">
                                    <label class="switch-row {{ $t['available'] ? '' : 'is-off' }}">
                                        <span><h4>{{ $t['label'] }}</h4>@if ($t['note'])<small>{{ $t['note'] }}</small>@endif</span>
                                        <input type="checkbox" role="switch" @checked($t['on']) wire:click="toggle(@js($t['id']), $event.target.checked)">
                                        <i class="switch" aria-hidden="true"></i>
                                    </label>
                                    @if ($t['description'])<p class="help">{{ $t['description'] }}</p>@endif
                                </div>
                            @endforeach

                        @elseif ($page === 'player')
                            <h3>Player</h3>
                            <p class="lead">Who you are online in {{ $g['name'] }}.</p>
                            @if ($confirming)
                                @php
                                    $change = collect($player)->firstWhere('id', $confirming[0])['change'] ?? [];
                                    $fill = fn ($t) => str_replace(['{previous}', '{value}'], [$confirming[1], $confirming[2]], (string) $t);
                                @endphp
                                <div class="confirm">
                                    <h4>{{ $fill($change['title'] ?? 'Change it?') }}</h4>
                                    <div class="confirm-choice">
                                        <strong>{{ $fill($change['skip_label'] ?? 'Just save') }}</strong>
                                        @if (! empty($change['skip_note']))<p>{{ $fill($change['skip_note']) }}</p>@endif
                                        <button type="button" class="button is-primary" wire:click="savePlayer(true)">{{ $fill($change['skip_label'] ?? 'Just save') }}</button>
                                    </div>
                                    @if (! empty($change['action_label']))
                                        <div class="confirm-choice">
                                            <strong>{{ $fill($change['action_label']) }}</strong>
                                            @if (! empty($change['action_note']))<p>{{ $fill($change['action_note']) }}</p>@endif
                                            <p class="muted">Renaming on the server runs in CrossCrease: open it, choose {{ $g['name'] }}, Game settings, Player.</p>
                                            <button type="button" class="button" wire:click="openLauncher" @disabled(! $launcherFound)>Open CrossCrease</button>
                                        </div>
                                    @endif
                                    <button type="button" class="button is-quiet" wire:click="cancelChange">Keep {{ $confirming[1] }}</button>
                                </div>
                            @else
                                <form wire:submit="savePlayer" class="player-form">
                                    @foreach ($player as $s)
                                        <div class="setting" wire:key="s-{{ $s['id'] }}">
                                            <label for="set-{{ $s['id'] }}"><h4>{{ $s['label'] }}</h4></label>
                                            @if ($s['secret'])
                                                <div class="secret-row">
                                                    <span class="secret-pill {{ $s['set'] ? 'is-ok' : 'is-bad' }}">{{ $s['set'] ? 'Set' : 'Not set' }}</span>
                                                    <span class="muted">Kept encrypted for your Windows account by CrossCrease. Change it there; Play asks for it when it is missing.</span>
                                                </div>
                                            @else
                                                <input id="set-{{ $s['id'] }}" type="text" wire:model="typed.{{ $s['id'] }}" spellcheck="false" autocomplete="off" maxlength="253">
                                                @error('typed.'.$s['id'])<p class="field-error">{{ $message }}</p>@enderror
                                            @endif
                                            @if ($s['description'])<p class="help">{{ $s['description'] }}</p>@endif
                                        </div>
                                    @endforeach
                                    <button type="submit" class="button is-primary">Save</button>
                                </form>
                            @endif

                        @elseif ($page === 'files')
                            <h3>{{ $pages['files'][0] }}</h3>
                            @if ($g['location'])
                                <p class="found is-ok"><i></i>Found on this PC</p>
                                <p><code class="path-code">{{ $g['location'] }}</code></p>
                                <p class="help">CrossCrease found your copy of the game here. To use another copy, choose it in CrossCrease.</p>
                            @else
                                <p class="found is-bad"><i></i>Not found yet</p>
                                <p class="help">Set up finds your copy of the game, or installs it from your own files, in CrossCrease.</p>
                                <button type="button" class="button is-primary" wire:click="setUp" @disabled(! $launcherFound)>Set up in CrossCrease</button>
                            @endif

                        @elseif ($page === 'downloads')
                            <h3>Downloads</h3>
                            <p class="lead">What CrossCrease downloads for {{ $g['name'] }}{{ $g['runtimeName'] ? ': '.$g['runtimeName'] : '' }}.</p>
                            <table class="plain-table">
                                <thead><tr><th>Download</th><th>Installed</th></tr></thead>
                                <tbody>
                                    @foreach ($installed as $package => $version)
                                        <tr><td>{{ $package }}</td><td>{{ $version ?? 'Not yet' }}</td></tr>
                                    @endforeach
                                </tbody>
                            </table>
                            @if ($g['missing'])
                                <p class="notice is-amber">CrossCrease downloads {{ implode(', ', $g['missing']) }} before the game starts.</p>
                                <button type="button" class="button is-primary" wire:click="setUp" @disabled(! $launcherFound)>Download in CrossCrease</button>
                            @else
                                <p class="help">Up to date for this launcher. CrossCrease checks for newer releases each time it starts.</p>
                            @endif
                        @endif
                    </div>
                </div>

                <footer class="dialog-foot">
                    <span class="muted">Covers, shortcuts and problem reports are in CrossCrease.</span>
                    <button type="button" class="button is-primary" wire:click="close">Done</button>
                </footer>
            </section>
        </div>
    @endif
</div>
