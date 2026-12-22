"""Build the bundled, offline OPRA catalog from a pinned database_v1.jsonl.

Input: https://github.com/opra-project/OPRA/blob/0b88ecd4e2bef7cf69fd5d50f1d06fb586c10865/dist/database_v1.jsonl
The redistributed data is CC BY-SA 4.0; see public/opra/LICENSE.md.
"""
import json
import sys
from pathlib import Path

source = Path(sys.argv[1])
target = Path(__file__).resolve().parents[1] / 'src/MP4A.Web/public/opra/catalog.json'
rows = [json.loads(line) for line in source.open(encoding='utf-8')]
vendors = {row['id']: row['data']['name'] for row in rows if row['type'] == 'vendor'}
products = {row['id']: row['data'] for row in rows if row['type'] == 'product'}
catalog = []
shapes = {'peak_dip': 0, 'low_shelf': 1, 'high_shelf': 2, 'low_pass': 3}
for row in rows:
    if row['type'] != 'eq':
        continue
    data = row['data']
    product = products.get(data.get('product_id'))
    if not product or product.get('type') != 'headphones':
        continue
    bands = data.get('parameters', {}).get('bands', [])
    if (len(bands) > 64 or not -24 <= data['parameters'].get('gain_db', 0) <= 6 or
            any(b.get('type') not in shapes or not 20 <= b['frequency'] <= 22000 or
                not -30 <= b.get('gain_db', 0) <= 24 or not .05 <= b.get('q', .7071) <= 30
                for b in bands)):
        continue
    catalog.append({
        'id': row['id'], 'model': vendors.get(product['vendor_id'], product['vendor_id']) + ' ' + product['name'],
        'kind': product.get('subtype', ''), 'author': data.get('author', ''),
        'source': data.get('details', ''), 'preamp': data['parameters'].get('gain_db', 0),
        'bands': [[b['frequency'], b.get('gain_db', 0), b.get('q', 0.7071), shapes[b['type']]] for b in bands],
    })
target.parent.mkdir(parents=True, exist_ok=True)
target.write_text(json.dumps(catalog, ensure_ascii=False, separators=(',', ':')), encoding='utf-8')
print(f'{len(catalog)} EQ entries; {target.stat().st_size} bytes')
