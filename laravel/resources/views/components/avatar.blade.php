@props(['id' => null, 'name' => '', 'size' => 32, 'dot' => null])
@php
    // The desktop launcher's colour for this player: a hash of the ID (31 * h + c, 32-bit) picks the hue.
    $hash = 0;
    foreach (mb_str_split((string) ($id ?: $name)) as $c) {
        $hash = ($hash * 31 + mb_ord($c)) & 0xFFFFFFFF;
    }
    if ($hash > 0x7FFFFFFF) $hash -= 0x100000000;
    $hue = abs($hash % 360);
    $letter = $name !== '' ? mb_strtoupper(mb_substr($name, 0, 1)) : '?';
@endphp
<span {{ $attributes->class(['avatar']) }} style="--size: {{ (int) $size }}px; --hue: {{ $hue }}" aria-hidden="true">
    {{ $letter }}
    @if ($dot)<i class="avatar-dot is-{{ $dot }}"></i>@endif
</span>
