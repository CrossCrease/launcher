<div x-data="palette(@js($items))" @open-palette.window="open()" @keydown.window.ctrl.k.prevent="open()" @keydown.window.meta.k.prevent="open()">
    <div class="palette-backdrop" x-show="shown" x-transition.opacity @click="close()" style="display: none">
        <div class="palette" @click.stop role="dialog" aria-label="Search">
            <label class="palette-input">
                <svg viewBox="0 0 20 20" aria-hidden="true"><circle cx="9" cy="9" r="5.5"/><path d="m13 13 4 4"/></svg>
                <input x-ref="input" x-model="query" placeholder="Find a game, player or page" @keydown.down.prevent="move(1)" @keydown.up.prevent="move(-1)" @keydown.enter.prevent="go()" @keydown.escape="close()">
            </label>
            <ul class="palette-list">
                <template x-for="(item, i) in results" :key="item.kind + item.label + item.sub">
                    <li :class="{ 'is-on': i === index }" @mouseenter="index = i" @click="go(i)">
                        <span class="palette-kind" x-text="item.kind" :style="item.accent ? '--accent:' + item.accent : ''"></span>
                        <span class="palette-label" x-text="item.label"></span>
                        <span class="palette-sub" x-text="item.sub"></span>
                    </li>
                </template>
                <li class="palette-none" x-show="!results.length">Nothing found.</li>
            </ul>
        </div>
    </div>
</div>
