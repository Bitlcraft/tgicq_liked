/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/listPack/aolTree.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   aolTree.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

function component (_gadget)
{
    this.g_RenamingBox = _gadget.selectedBox;
}
component.prototype.getParentRow = function(startingRow)
{
    if(startingRow && startingRow.tag != this._gadget.tag)
    {
        var parentRowsBox = startingRow.parent; 
        var parentRow = parentRowsBox.parent; 
        if(parentRow)
        {
            return parentRow;
        }
    }
    return 0;
}
component.prototype.getNumChildRows = function(startingRow)
{
    if(!startingRow)
    {
        startingRow = this._gadget;
    }
    var rowsBox = startingRow.getBoxByTag("rows");
    if(rowsBox)
    {
        return rowsBox.childCount;
    }
    return 0;
}
component.prototype.getChildRows = function(startingRow)
{
    if(!startingRow)
    {
        startingRow = this._gadget;
    }
    var rowsBox = startingRow.getBoxByTag("rows");
    if(rowsBox)
    {
        var collection = new Array();
        var numChildren = rowsBox.childCount;
        for(var i=0; i<numChildren; i++)
        {
            collection[i] = rowsBox.getChildAt(i);
        }
        return collection;
    }
    return 0;
}
component.prototype.getChildRowsAsArray = function(startingRow)
{
    if(!startingRow)
    {
        startingRow = this._gadget;
    }
    var rowsBox = startingRow.getBoxByTag("rows");
    if(rowsBox)
    {
        var collection = shell.serviceManager.basics.array;
        var numChildren = rowsBox.childCount;
        for(var i=0; i<numChildren; i++)
        {
            collection.addValue(rowsBox.getChildAt(i));
        }
        return collection;
    }
    return 0;
}
component.prototype.addChildRowAt = function(row, parentRow, index, type)
{
    if(!row || index < 0) {
        return 0;
    }
    else
    {
        if(!parentRow) {
            parentRow = this._gadget;
        }
        var rowsBox = parentRow.getBoxByTag("rows");
        if(!rowsBox)
        {
            rowsBox = this.scene.createBox("rows");
            parentRow.addChild(rowsBox, (type) ? type : "default");
        }
        if(rowsBox)
        {
            rowsBox.insertChildAt(row, index, (type) ? type : "default");
            parentRow.setAttribute("container", "true");
            return rowsBox.getChildAt(index);
        }
    }
    return 0;
}
component.prototype.addChildRow = function(row, parentRow, type)
{
    return this.addChildRowAt(row, parentRow, this.getNumChildRows(parentRow), type);
}
component.prototype.getChildRowAt = function(startingRow, index)
{
    if(index >= 0) {
        if(!startingRow)
        {
            startingRow = this._gadget;
        }
        var rowsBox = startingRow.getBoxByTag("rows");
        if(rowsBox)
        {
            var numChildren = rowsBox.childCount;
            if(index < numChildren && index >= 0)
            {
                return rowsBox.getChildAt(index);
            }
        }
    }
    return 0;
}
component.prototype.renameRow = function(index, finishCallBackFunction, finishCallBackContext)
{
    var selectedBox = 0;
    if(index >= 0)
    {
        selectedBox = this._gadget.getBoxAtRow(index);
    }
    else
    {
        selectedBox = this._gadget.selectedBox;
    }
    return this.renameRowBox(selectedBox, finishCallBackFunction, finishCallBackContext);
}
component.prototype.renameRowBox = function(pRowBox, finishCallBackFunction, finishCallBackContext)
{
    var rowBox = pRowBox;
    if(rowBox)
    {
        if(this.isValidRow(rowBox))
        {
            rowBox = rowBox.firstChild;
        }
        if(rowBox && rowBox.tag == "aolTreeCell")
        {
            return this.renameTreeCell(rowBox,finishCallBackFunction, finishCallBackContext);
        }
    }
    return false;
}
component.prototype.renameTreeCell = function(cell,finishCallBackFunction, finishCallBackContext)
{
    this.g_RenamingBox = cell;
    return cell.enableRenaming(finishCallBackFunction, finishCallBackContext);
}
component.prototype.getNumColumns = function()
{
    if(this._gadget.getBoxByTag("columns"))
    {
        return this._gadget.getBoxByTag("columns").childCount;
    }
    else
    {
        return 1;
    }
}
component.prototype.isValidRow = function(rowBox)
{
    return (rowBox.tag == "aolTreeRow" || rowBox.tag == "aolRow" || rowBox.tag == "aolListItem");
}
component.prototype.getTreePath = function()
{
    if(this._gadget.selectedBox)
    {
        return this.createTreePath(this._gadget.selectedBox.firstChild);
    }
    return 0;
}
component.prototype.createTreePath = function(treeNode)
{
    var currentParent = treeNode.parent.parent;  
    if(currentParent && currentParent.tag == "rows")
    {
        currentParent = currentParent.previousBox;
        if(currentParent.tag == "aolTreeCell")
        {
            return this.createTreePath(currentParent) + "/" + treeNode.getAttribute("label");
        }
    }
    if(!currentParent || currentParent == this._gadget)
    {
        return treeNode.getAttribute("label"); 
    }
    return treeNode.getAttribute("label");
}
component.prototype.addRow = function(parentTreeBox, defaultText, iconSrc, selIconSrc, rowStroke, enableRenaming, type)
{
    var parentRow = 0;
    if(!parentTreeBox)
    {
        parentRow = this._gadget;
    }
    else
    {
        parentRow = parentTreeBox.parent; 
    }
    var treeRow = this.scene.createBox("aolTreeRow");
    if(rowStroke)
    {
        treeRow.setAttribute("rowStroke", "true");
    }
    var numColumns = this._gadget.getBoxByTag("columns").childCount;
    for(var i=0; i<numColumns-1; i++)
    {
        var textCell = this.scene.createBox("aolTextCell");
        if (textCell)
        {
            textCell.setAttribute("value", "");
            treeRow.insertChildAt(textCell,0, (type) ? type : "default");
        }
    }
    var rowsBox = parentRow.getBoxByTag("rows");
    if(!rowsBox)
    {
        rowsBox = this.scene.createBox("rows");
        if (rowsBox)
        {
            parentRow.insertChildAt(rowsBox, parentRow.childCount, (type) ? type : "default");
        }
    }
    rowsBox.insertChildAt(treeRow, rowsBox.childCount, (type) ? type : "default");
    var grandParentTreeCell = parentRow.getBoxByTag("aolTreeCell");
    if(grandParentTreeCell)
    {
        grandParentTreeCell.setAttribute("container", "true");
    }
    if(!defaultText || defaultText.length == 0)
    {
        defaultText = "New Tree Item";
    }
    var treeCell = this.scene.createBox("aolTreeCell");
    treeCell.setAttribute("label", defaultText);
    treeCell.setAttribute("icon", iconSrc);
    treeCell.setAttribute("iconSelected", selIconSrc);
    treeCell.setAttribute("container", "false");
    treeRow.insertChildAt(treeCell, 0, (type) ? type : "default");
    if(enableRenaming)
    {
        this.renameTreeCell(treeCell);
    }
    return treeRow;
}
component.prototype.addCustomRow = function(cellArray, parentTreeBox, rowStroke, type)
{
    var parentRow = 0;
    if(!parentTreeBox)
    {
        parentRow = this._gadget;
    }
    else
    {
        parentRow = parentTreeBox.parent; 
    }
    var treeRow = this.scene.createBox("aolTreeRow");
    if(rowStroke)
    {
        treeRow.setAttribute("rowStroke", "true");
    }
    var numColumns = this._gadget.getBoxByTag("columns").childCount;
    if(cellArray && cellArray.count > 0)
    {
        for(var i=0; (i<numColumns) && (i<cellArray.count); i++)
        {
            treeRow.addChild(cellArray.getValue(i), (type) ? type : "default");
        }
    }
    var rowsBox = parentRow.getBoxByTag("rows");
    if(!rowsBox)
    {
        rowsBox = this.scene.createBox("rows");
        if (rowsBox)
            parentRow.insertChildAt(rowsBox, parentRow.childCount, (type) ? type : "default");
    }
    if (rowsBox)
        rowsBox.insertChildAt(treeRow, rowsBox.childCount, (type) ? type : "default");
    var grandParentTreeCell = parentRow.getBoxByTag("aolTreeCell");
    if(grandParentTreeCell)
    {
        grandParentTreeCell.setAttribute("container", "true");
    }
    return treeRow;
}
component.prototype.removeRow = function(row)
{
    if(!row)
    {
        row = this._gadget.selectedBox;
        if(!row)
        {
            return; 
        }
    }
    if(row.tag =="aolTreeCell")
    {
        row = row.parent; 
    }
    if(row.tag == "aolTreeRow")
    {
        var rowsBox = row.parent; 
        rowsBox.deleteChild(row);
    }
    if(rowsBox.childCount == 0 && rowsBox.parent.getBoxByTag("aolTreeCell"))
    {
        rowsBox.parent.getBoxByTag("aolTreeCell").setAttribute("container", "false");
    }
}
component.prototype.selectionChanged = function()
{
    if(this.g_RenamingBox)
    {
        if(this.g_RenamingBox.getAttribute("renaming") == "true")
        {
            this.g_RenamingBox.saveRenaming();
        }
        this.g_RenamingBox = 0;
    }
}
