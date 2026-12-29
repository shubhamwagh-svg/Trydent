const fs = require('fs');
const path = require('path');

const appComponentPath = path.join(__dirname, 'src', 'app', 'app.component.ts');
const stylesCssPath = path.join(__dirname, 'src', 'styles.css');

console.log('Reading app.component.ts...');
let appComponentContent = fs.readFileSync(appComponentPath, 'utf8');

// Find the start and end of styles: [` ... `]
const stylesStartTag = '  styles: [`';
const stylesEndTag = "  `]";

const startIndex = appComponentContent.indexOf(stylesStartTag);
if (startIndex === -1) {
    console.error('Could not find styles start tag in app.component.ts');
    process.exit(1);
}

const endIndex = appComponentContent.indexOf(stylesEndTag, startIndex);
if (endIndex === -1) {
    console.error('Could not find styles end tag in app.component.ts');
    process.exit(1);
}

// Extract the CSS content
const cssContent = appComponentContent.substring(startIndex + stylesStartTag.length, endIndex);

console.log('Appending styles to styles.css...');
let stylesCssContent = fs.readFileSync(stylesCssPath, 'utf8');
stylesCssContent += '\n\n/* --- Component Styles --- */\n' + cssContent;
fs.writeFileSync(stylesCssPath, stylesCssContent, 'utf8');

console.log('Replacing styles block in app.component.ts with empty array...');
// Replace styles: [` ... `] with styles: []
const beforeStyles = appComponentContent.substring(0, startIndex);
const afterStyles = appComponentContent.substring(endIndex + stylesEndTag.length);
appComponentContent = beforeStyles + '  styles: []' + afterStyles;

fs.writeFileSync(appComponentPath, appComponentContent, 'utf8');
console.log('Styles moved successfully!');
