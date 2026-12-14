/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/inputPack/aolSmartBox.js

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

 File Name:   aolSmartBox.js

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
    this.caseSensitiveAutoComplete = true;
    this.inputBox = null;
    this.bUsePlainText = false;
}
component.prototype.AppendTextItem = function(value)
{
    var cell = this.scene.createBox("aolCell");
    if (cell)
    {
        cell.setAttribute("value", value);
        cell.setStyle("maxWidth", "auto");
        cell.setStyle("flex", "1");
        if (this.bUsePlainText)
        {
            cell.setAttribute("plaintext", "true");
        }
        var listItem = this.scene.createBox("aolListItem");
        if (listItem)
        {
            listItem.addChild(cell);
            this.AppendListItem(listItem);
        }
    }
}
component.prototype.AppendStructItem = function(structObject)
{
    var cell = this.scene.createBox("aolCell");
    if (cell)
    {
        var displayValue = "";
        var actualValue = null;
        try
        {
            displayValue = structObject.displayText;
            actualValue = structObject.value;
        }
        catch (err)
        {
            ;
        }
        cell.setAttribute("value", displayValue);
        if(actualValue)
        {
            cell.setAttribute("actualValue", actualValue);
        }
        cell.setStyle("maxWidth", "auto");
        cell.setStyle("flex", "1");
        if (this.bUsePlainText)
        {
            cell.setAttribute("plaintext", "true");
        }
        var listItem = this.scene.createBox("aolListItem");
        if (listItem)
        {
            listItem.addChild(cell);
            this.AppendListItem(listItem);
        }
    }
}
component.prototype.AppendListItem = function(listItem)
{
    if(listItem)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var rows = listbox.getBoxByTag("rows");
            if (rows)
            {
                rows.addChild(listItem);
            }
        }
    }
}
component.prototype.insertItems = function(listStrings, lookupType, isJSArray)
{
    if (listStrings)
    {
        var listbox = this.GetListPart();
        if (listbox != null && listbox.rowCount > 0)
        {
            this.ClearList();
        }
        this.bUsePlainText = (this._gadget.getAttribute("usePlainText") == "true");
        var numItems = isJSArray ? listStrings.length : listStrings.count;
        var appendFuncPtr = (lookupType == 0) ? this.AppendTextItem : this.AppendStructItem;
        for (i=0; i<numItems; i++)
        {
            var theItem = isJSArray ? listStrings[i] : listStrings.valueAtIndex(i);
            appendFuncPtr.call(this, theItem);
        }
    }
}
component.prototype.onUpdate = function()
{
    this.SetSelectedItem(0);
    this.UpdateInputBox(true);
}
component.prototype.onClose = function()
{
    var inputBox = this.GetInputPart();
    if (inputBox)
        inputBox.removeAttribute("smartBox", "true");
}
component.prototype.onKeyAccept = function(key,force)
{
    var event = shell.currentEvent;
    if (key == "TAB" && event)
    {
        event.preventDefault();
    }
    this.onAccept(force);
}
component.prototype.onAccept = function(force)
{
    var inputBox = this.GetInputPart();
    if (inputBox)
    {
        var text = this.GetSelectedItemText();
        if (text != "")
        {
            inputBox.removeAttribute("smartBox", "true");
            this.SetEditPartInputText(text, false, true, force);
        }
        inputBox.RemoveSelection();
    }
}
component.prototype.onMouseDown = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        var targetBox = event.targetBox;
        if (targetBox)
        {
            var listBox = this.GetListPart();
            if (listBox)
            {
                var index = listBox.selectedIndex;
                if (index >= 0)
                {
                    var rowBox = listBox.getBoxAtRow(index);
                    if (rowBox)
                    {
                        var cellBox = rowBox.getBoxByTag("aolCell");
                        if (cellBox && cellBox == targetBox)
                        {
                            this.UpdateInputBox(false);
                            this.onAccept(true);
                        }
                    }
                }
            }
        }
    }
}
component.prototype.onBack = function()
{
    var text = this.GetSelectedItemText();
    if (text != "")
    {
        var inputBox = this.GetInputPart();
        if (inputBox)
        {
            inputBox.OnDelete();
        }
    }
}
component.prototype.onSelectUp = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var row = this.GetSelectedItem();
            if(row == 0)
            {
                row = listbox.rowCount;
            }
            if (row > 0)
            {
                this.SetSelectedItem(--row);
                this.UpdateInputBox(false);
            }
        }
    }
}
component.prototype.onSelectDown = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var row = this.GetSelectedItem();
            if (row < 0)
            {
                row = 0;
                this.SetSelectedItem(0);
            }
            else
            {
                ++row;
                if (row >= listbox.rowCount)
                {
                    row = 0;
                }
                this.SetSelectedItem(row);
            }
            this.UpdateInputBox(false);
        }
    }
}
component.prototype.onSelectFirst = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            this.SetSelectedItem(0);
            this.UpdateInputBox(false);
        }
    }
}
component.prototype.onSelectLast = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            this.SetSelectedItem(listbox.rowCount-1);
            this.UpdateInputBox(false);
        }
    }
}
component.prototype.onSelectPageUp = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var index = listbox.firstVisibleRowIndex;
            if(index > 0)
            {
                index -= (listbox.lastVisibleRowIndex-listbox.firstVisibleRowIndex);
            }
            this.SetSelectedItem(index);
            listbox.scrollToRow(0);
            listbox.scrollToRow(index);
            this.UpdateInputBox(false);
        }
    }
}
component.prototype.onSelectPageDown = function()
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var index = listbox.lastVisibleRowIndex;
            if(index >= listbox.rowCount)
            {
                index = listbox.rowCount -1;
            }
            this.SetSelectedItem(index);
            listbox.scrollToRow(listbox.rowCount);
            listbox.scrollToRow(index);
            this.UpdateInputBox(false);
        }
    }
}
component.prototype.onMouseWheelScroll = function(directionModifier)
{
    if (this._gadget.opened == true)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var index = listbox.firstVisibleRowIndex;
            listbox.scrollToRow(index+directionModifier);
        }
    }
}
component.prototype.sendCmdToInput = function(cmd)
{
    if (this._gadget.opened == true)
    {
        var inputBox = this.GetInputPart();
        if (inputBox)
        {
            var inputField = inputBox.getPartById("inputField");
            if(inputField)
            {
                inputField.execCmd(cmd, 0, null);
            }
        }
    }
}
component.prototype.GetInputPart = function()
{
    return this.inputBox;
}
component.prototype.GetListPart = function()
{
    return this._gadget.getBoxByTag("aolListBox");
}
component.prototype.UpdateInputBox = function(selectNew)
{
    var matched = false;
    var inputBox = this.GetInputPart();
    if (inputBox)
    {
        var selStartIndex = inputBox.getSelectionStart();
        var selEndIndex = inputBox.getSelectionEnd();
        var newText = this.GetSelectedItemText();
        if (newText != "")
        {
            matched = true;
            if (selectNew)
            {
                var editText = this.GetEditPartInputText();
                if ( this.caseSensitiveAutoComplete )
                {
                    if ( 0 != newText.indexOf( editText ) )
                    {
                        matched = false;
                    }
                }
                else
                {
                    if ( 0 != newText.toLowerCase().indexOf( editText.toLowerCase() ) )
                    {
                        matched = false;
                    }
                }
            }
            if (matched)
            {
                if (selectNew)
                {
                    this.SetEditPartInputText(newText, selectNew, false, false);
                }
                else
                {
                    this.ReplaceCurrentToken(newText);
                }
            }
        }
    }
    return matched;
}
component.prototype.GetSelectedItemText = function()
{
    var text = "";
    var row = this.GetSelectedItem();
    if (row >= 0)
    {
        var listbox = this.GetListPart();
        if (listbox)
        {
            var rowBox = listbox.getBoxAtRow(row);
            if (rowBox)
            {
                var cellBox = rowBox.getBoxByTag("aolCell");
                if (cellBox)
                {
                    text = cellBox.getAttribute("actualValue");
                    if(text == null)
                    {
                        text = cellBox.getAttribute("value");
                        if (text == null)
                        {
                            text = "";
                        }
                    }
                }
            }
        }
    }
    return text;
}
component.prototype.GetSelectedItem = function()
{
    var item = -1;
    var listbox = this.GetListPart();
    if (listbox)
    {
        item = listbox.selectedIndex;
    }
    return item;
}
component.prototype.SetSelectedItem = function(item)
{
    var listbox = this.GetListPart();
    if (listbox)
    {
        listbox.cursorIndex = item;
        listbox.selectedIndex = item;
    }
}
component.prototype.ClearList = function()
{
    var listbox = this.GetListPart();
    if (listbox)
    {
        listbox.deleteAllItems();
    }
}
component.prototype.GetPrePartInputText = function()
{
    return this.GetInputPart() ? this.GetInputPart().GetPrePartInputText() : "";
}
component.prototype.GetPostPartInputText = function()
{
    return this.GetInputPart() ? this.GetInputPart().GetPostPartInputText() : "";
}
component.prototype.GetEditPartInputText = function()
{
    return this.GetInputPart() ? this.GetInputPart().GetEditPartInputText() : "";
}
component.prototype.ReplaceCurrentToken = function(editText, selectNew)
{
    return this.GetInputPart() ? this.GetInputPart().ReplaceCurrentToken(editText, selectNew) : "";
}
component.prototype.SetEditPartInputText = function(editText, selectNew, isAccepting, force)
{
    return this.GetInputPart() ? this.GetInputPart().SetEditPartInputText(editText, selectNew,isAccepting, force) : "";
}
component.prototype.LTrim = function(str)
{
    var whitespace = new String(" \t\n\r");
    var s = new String(str);
    if (whitespace.indexOf(str.charAt(0)) >= 0)
    {
        var pos=0, m = str.length;
        while ((pos < m) && (whitespace.indexOf(str.charAt(pos)) >= 0))
        {
            pos++; 
            s = str.substring(pos, m);
        }
    }
    return s;
}
component.prototype.attachInputBox = function(inputBox)
{
    this.inputBox = inputBox;
}
component.prototype.detachInputBox = function()
{
    this.inputBox = null;
}
component.prototype.setCaseSensitiveAutoComplete = function(caseSensitive)
{
    this.caseSensitiveAutoComplete = caseSensitive;
}
component.prototype.onBoxDestroyed = function()
{
    var inputBox = this.GetInputPart();
    if (inputBox) 
    {
        inputBox.detachStringLookupCallback();
    }
}