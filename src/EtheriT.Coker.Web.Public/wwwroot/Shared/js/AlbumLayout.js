// 瀑布式相簿的排版計算（純計算、不碰 DOM），由 Frame.js 呼叫。
// 目標：不論倍率怎麼設，上下圖片的間隔固定、各欄底部齊平；做法是小幅調整圖片高度（裁邊）並挑出裁切最少的擺放順序。
window.AlbumLayout = (function () {
    // 目前順序的高度縮放都在這個倍數內就直接採用，盡量保留使用者排的順序
    const GOOD_SCALE = 1.2;
    // 高度縮放的極限（最多裁掉約四成）；超過就改用其他排法
    const MAX_SCALE = 1.67;
    const SEARCH_ROUNDS = 1200;
    // 2 倍圖上方沒有圖可以調整時，用極硬的彈簧把兩個邊界黏在一起
    const RIGID_STIFFNESS = 10000;

    // 固定種子的亂數：同樣的圖每次都排出同樣的結果，重新整理不會跳動
    function createRandom() {
        var seed = 20261223;
        return function () {
            seed = (seed * 16807) % 2147483647;
            return seed / 2147483647;
        };
    }

    // 照 masonry 的規則擺放：找範圍內最高那欄最低的位置，同高取最左
    function place(tiles, order, cols) {
        var bottoms = new Array(cols).fill(0);
        return order.map(function (index) {
            var tile = tiles[index];
            var col = 0;
            var top = Infinity;
            for (var start = 0; start + tile.span <= cols; start++) {
                var groupTop = Math.max.apply(null, bottoms.slice(start, start + tile.span));
                if (groupTop < top) {
                    top = groupTop;
                    col = start;
                }
            }
            bottoms.fill(top + tile.height + tile.extra, col, col + tile.span);
            return { index: index, col: col, span: tile.span, height: tile.height, extra: tile.extra, scale: 1 };
        });
    }

    // 解對稱正定的聯立方程式（Cholesky）；每列第一個非零值之前必為零，直接跳過才能應付上百張圖
    function solveSystem(matrix, vector) {
        var size = vector.length;
        var starts = matrix.map(function (row) { return row.findIndex(function (value) { return value !== 0; }); });
        for (var i = 0; i < size; i++) {
            for (var j = starts[i]; j <= i; j++) {
                var sum = matrix[i][j];
                for (var k = Math.max(starts[i], starts[j]); k < j; k++) sum -= matrix[i][k] * matrix[j][k];
                matrix[i][j] = i === j ? Math.sqrt(Math.max(sum, 1e-12)) : sum / matrix[j][j];
            }
        }
        for (var row = 0; row < size; row++) {
            for (var a = starts[row]; a < row; a++) vector[row] -= matrix[row][a] * vector[a];
            vector[row] /= matrix[row][row];
        }
        for (var back = size - 1; back >= 0; back--) {
            for (var b = back + 1; b < size; b++) vector[back] -= matrix[b][back] * vector[b];
            vector[back] /= matrix[back][back];
        }
        return vector;
    }

    // 把每段圖片當成彈簧：2 倍圖的上下緣與相簿底部是未知的邊界，求出整體變形最小的位置。
    // 每段的 scale 寫回圖片，回傳 cost（越小越好）與 worst（最大的縮放倍數）
    function fit(placed, cols) {
        // 邊界 0 是相簿頂端，最後一個邊界是底部
        var edgeCount = 1;
        var springs = [];
        var columns = Array.from({ length: cols }, function () { return { edge: 0, tiles: [], isUsed: false }; });

        function closeColumn(column, edge) {
            springs.push({ from: column.edge, to: edge, tiles: column.tiles });
            column.tiles = [];
        }

        placed.forEach(function (tile) {
            var covered = columns.slice(tile.col, tile.col + tile.span);
            covered.forEach(function (column) { column.isUsed = true; });
            if (tile.span === 1) {
                covered[0].tiles.push(tile);
                return;
            }
            var top = edgeCount++;
            var bottom = edgeCount++;
            covered.forEach(function (column) {
                closeColumn(column, top);
                column.edge = bottom;
            });
            springs.push({ from: top, to: bottom, tiles: [tile] });
        });
        // 圖片比欄數少時，整欄空白的欄不參與對齊；張數夠卻空出一欄則視為排不出來
        var hasEmptyColumn = placed.length >= cols && columns.some(function (column) { return !column.isUsed; });
        var end = edgeCount++;
        columns.forEach(function (column) { if (column.isUsed) closeColumn(column, end); });

        var size = edgeCount - 1;
        var matrix = Array.from({ length: size }, function () { return new Array(size).fill(0); });
        var vector = new Array(size).fill(0);
        springs.forEach(function (spring) {
            spring.height = 0;
            spring.extra = 0;
            spring.tiles.forEach(function (tile) {
                spring.height += tile.height;
                spring.extra += tile.extra;
            });
            var stiffness = spring.height ? 1 / spring.height : RIGID_STIFFNESS;
            var pull = stiffness * (spring.height + spring.extra);
            var from = spring.from - 1;
            var to = spring.to - 1;
            matrix[to][to] += stiffness;
            vector[to] += pull;
            if (from < 0) return;
            matrix[from][from] += stiffness;
            matrix[from][to] -= stiffness;
            matrix[to][from] -= stiffness;
            vector[from] -= pull;
        });
        var edges = [0].concat(solveSystem(matrix, vector));

        var cost = hasEmptyColumn ? placed.length : 0;
        var worst = hasEmptyColumn ? Infinity : 1;
        springs.forEach(function (spring) {
            if (!spring.height) return;
            var scale = Math.max((edges[spring.to] - edges[spring.from] - spring.extra) / spring.height, 0.01);
            var strength = Math.max(scale, 1 / scale);
            worst = Math.max(worst, strength);
            // 四次方：寧可很多張各裁一點，也不要一張裁很多
            cost += spring.tiles.length * Math.pow(Math.log(strength), 4);
            spring.tiles.forEach(function (tile) { tile.scale = scale; });
        });
        return { placed: placed, cost: cost, worst: worst };
    }

    // 從目前順序開始隨機搬動圖片，變好才保留
    function search(tiles, cols, order) {
        var random = createRandom();
        var best = fit(place(tiles, order, cols), cols);
        var rounds = Math.min(SEARCH_ROUNDS, SEARCH_ROUNDS * 40 / tiles.length);
        for (var round = 0; round < rounds && best.worst > GOOD_SCALE; round++) {
            var next = order.slice();
            var from = Math.floor(random() * next.length);
            var to = Math.floor(random() * next.length);
            if (round % 2) {
                next.splice(to, 0, next.splice(from, 1)[0]);
            } else {
                next[from] = order[to];
                next[to] = order[from];
            }
            var result = fit(place(tiles, next, cols), cols);
            if (result.cost < best.cost) {
                best = result;
                order = next;
            }
        }
        best.order = order;
        return best;
    }

    // photos：[{ single: { height, extra }, double: { height, extra } 或 null }]，double 有值代表 2 倍圖。
    // 回傳擺放順序與哪些圖要暫時改用 1 倍（這個欄數下 2 倍圖太多，怎麼排都會留洞時才會用到）
    function plan(photos, cols) {
        var spans = photos.map(function (photo) { return photo.double ? Math.min(2, cols) : 1; });
        var order = photos.map(function (_, index) { return index; });
        for (;;) {
            var result = search(toTiles(photos, spans), cols, order);
            var doubles = spans.filter(function (span) { return span === 2; }).length;
            if (result.worst <= MAX_SCALE || !doubles) return { order: result.order, spans: spans };
            // 一次改一成，張數多時才不會重算太多輪
            for (var i = Math.ceil(doubles / 10); i > 0; i--) spans[spans.lastIndexOf(2)] = 1;
            order = result.order;
        }
    }

    function toTiles(photos, spans) {
        return photos.map(function (photo, index) {
            var size = spans[index] === 2 ? photo.double : photo.single;
            return { span: spans[index], height: size.height, extra: size.extra };
        });
    }

    // 依 plan 的結果算出每張圖實際的欄、上緣與圖片高度
    function arrange(photos, cols, layoutPlan) {
        var placed = fit(place(toTiles(photos, layoutPlan.spans), layoutPlan.order, cols), cols).placed;
        var bottoms = new Array(cols).fill(0);
        placed.forEach(function (tile) {
            var scale = Math.min(Math.max(tile.scale, 1 / MAX_SCALE), MAX_SCALE);
            tile.top = Math.max.apply(null, bottoms.slice(tile.col, tile.col + tile.span));
            tile.imageHeight = tile.height * scale;
            bottoms.fill(tile.top + tile.imageHeight + tile.extra, tile.col, tile.col + tile.span);
        });
        return { tiles: placed, bottoms: bottoms };
    }

    return { plan: plan, arrange: arrange };
})();
