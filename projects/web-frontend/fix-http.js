const fs = require('fs');
const path = require('path');

const appComponentPath = path.join(__dirname, 'src', 'app', 'app.component.ts');

console.log('Reading app.component.ts...');
let content = fs.readFileSync(appComponentPath, 'utf8');

const replacements = [
    {
        target: 'this.http.get(`${this.baseApiUrl}/replenishment`).subscribe((res: any[]) =>',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/replenishment`).subscribe((res: any[]) =>'
    },
    {
        target: 'this.http.get(`${this.baseApiUrl}/rfidmaster`).subscribe((res: any[]) =>',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/rfidmaster`).subscribe((res: any[]) =>'
    },
    {
        target: 'this.http.get(`${this.baseApiUrl}/medicinemaster`).subscribe((res: any[]) =>',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/medicinemaster`).subscribe((res: any[]) =>'
    },
    {
        target: 'this.http.get(`${this.baseApiUrl}/warehouse`).subscribe((res: any[]) =>',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/warehouse`).subscribe((res: any[]) =>'
    },
    {
        target: 'this.http.get(`${this.baseApiUrl}/reports/inventory`).subscribe((res: any[]) =>',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/reports/inventory`).subscribe((res: any[]) =>'
    },
    {
        target: 'this.http.get(`${this.baseApiUrl}/trace/trace?query=${encodeURIComponent(this.traceQuery)}`).subscribe({',
        replace: 'this.http.get<any>(`${this.baseApiUrl}/trace/trace?query=${encodeURIComponent(this.traceQuery)}`).subscribe({'
    }
];

let replacedCount = 0;
for (const r of replacements) {
    if (content.includes(r.target)) {
        content = content.replace(r.target, r.replace);
        replacedCount++;
    } else {
        console.warn(`Could not find target string: ${r.target.substring(0, 50)}...`);
    }
}

fs.writeFileSync(appComponentPath, content, 'utf8');
console.log(`Replaced ${replacedCount} HTTP calls successfully!`);
