export function utf8ByteLength(value) {
    if (!value) {
        return 0;
    }

    let bytes = 0;
    for (let index = 0; index < value.length; index += 1) {
        const codeUnit = value.charCodeAt(index);
        if (codeUnit <= 0x7f) {
            bytes += 1;
        } else if (codeUnit <= 0x7ff) {
            bytes += 2;
        } else if (
            codeUnit >= 0xd800
            && codeUnit <= 0xdbff
            && index + 1 < value.length
            && value.charCodeAt(index + 1) >= 0xdc00
            && value.charCodeAt(index + 1) <= 0xdfff
        ) {
            bytes += 4;
            index += 1;
        } else {
            bytes += 3;
        }
    }

    return bytes;
}

export function addResponseMetrics(response, durationMetric, sizeMetric) {
    durationMetric.add(response.timings.duration);
    sizeMetric.add(utf8ByteLength(response.body));
}
