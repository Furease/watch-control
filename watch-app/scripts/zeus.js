const path = require('path')
const moduleAlias = require('module-alias')

const zeusRoot = path.resolve(__dirname, '..', 'node_modules', '@zeppos', 'zeus-cli')
moduleAlias(zeusRoot)
require(path.join(zeusRoot, 'bin', 'main.js'))
