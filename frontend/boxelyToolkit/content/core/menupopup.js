/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/core/menupopup.js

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

 File Name:   menupopup.js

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
    this.visibleItemArray = null;
    this.invisibleItemBelowArray = null;
    this.invisibleItemAboveArray = null;
    this.upBtnTimer = null;
    this.downBtnTimer = null;
    this.timerInterval = 150;
    this.overflow = false;
}
component.prototype.getPartByIdHelper = function(id)
{
    var container = this._gadget.getPartById("container");
    if (container)
    {
        var child = container.firstChild;
        while (child)
        {
            if (child && child.id == id) return child;
            child = child.nextSibling;
        }
    }
    return null;
}
component.prototype.onShutting = function()
{
    this.clearArrays();
    this.hideButtons();
}
component.prototype.onPopupVerticalOverflowChange = function()
{
    var event = shell.currentEvent;
    if (event && event.attributeName == "overflowYAfterAdjust")
    {
        var str = this._gadget.getAttribute("overflowYAfterAdjust");
        if (str && str == "false")
        {
            this.hideButtons();
        }
        else if (str && str == "true")
        {
            this.showButtons();
        }
    }
}
component.prototype.hideButtons = function()
{
    var upButton = this.getPartByIdHelper("scrollUp");
    if (upButton)
    {
        upButton.collapsed = true;
    }
    var downButton = this.getPartByIdHelper("scrollDown");
    if (downButton)
    {
        downButton.collapsed = true;
    }
    this.overflow = false;
}
component.prototype.showButtons = function()
{
    if (this.createArrays() == false) return;
    this.overflow = true;
    var oldHeight = this._gadget.contentHeight;
    var layoutParent = this._gadget.parent;
    if (this._gadget.layered)
    {
        var anchor = this._gadget.anchor;
        if (anchor)
        {
            layoutParent = anchor;
        }
    }
    if (layoutParent == null) return;
    var parentScreenX = layoutParent.screenX;
    var parentScreenY = layoutParent.screenY;
    var monitorRect = appUtils.monitorRectFromPoint(parentScreenX, parentScreenY);
    if (monitorRect.left == 0 && monitorRect.right == 0 && monitorRect.top == 0 && monitorRect.bottom == 0)
    {
        monitorRect = appUtils.monitorRectFromPoint(parentScreenX + layoutParent.boxWidth, parentScreenY + layoutParent.boxHeight);
        if (monitorRect.left == 0 && monitorRect.right == 0 && monitorRect.top == 0 && monitorRect.bottom == 0)
        {
            monitorRect = appUtils.monitorRectFromPoint(0, 0);
        }
    }
    var upButton = this.getPartByIdHelper("scrollUp");
    if (upButton)
    {
        upButton.collapsed = false;
    }
    var downButton = this.getPartByIdHelper("scrollDown");
    if (downButton)
    {
        downButton.collapsed = false;
    }
    this.scene.layout();
    if (this._gadget.screenY < monitorRect.top)
    {
        this._gadget.top = this._gadget.top - (this._gadget.contentHeight - oldHeight);
        this.scene.layout();
    }
    var totalHeight = this._gadget.contentHeight; 
    if (this._gadget.overflowHeight > 0)
    {
        totalHeight = this._gadget.overflowHeight;
    }
    var screenHeight = monitorRect.bottom - monitorRect.top;
    var checkTop = false;
    var checkBottom = false;
    var truncatedHeight = 0;
    if (this._gadget.screenY + totalHeight > monitorRect.bottom)
    {
        checkBottom = true;
        truncatedHeight = monitorRect.bottom - this._gadget.screenY;
    }
    else if (this._gadget.screenY < monitorRect.top)
    {
        checkTop = true;
        truncatedHeight = totalHeight - (monitorRect.top  - this._gadget.screenY);
    }
    else
    {
        this.clearArrays();
        return;  
    }
    var topOffset = 0;
    var child = this._gadget.firstPopupChild;
    if (child && child.parent)
    {
        child = child.parent.lastChild;
    }
    var visibleFlag = false;
    while (child)
    {
        if (this.isSelectable(child))
        {
            if (visibleFlag)
            {
                this.visibleItemArray.splice(0, 0, child);
            }
            else
            {
                var childHeight = child.boxHeight + child.getStyle("marginTop").intValue + child.getStyle("marginBottom").intValue;
                if (totalHeight > truncatedHeight)
                {
                    child.collapsed = true;
                    this.invisibleItemBelowArray.splice(0, 0, child);
                    totalHeight -= childHeight;
                    if (checkTop)
                    {
                        topOffset += childHeight;
                    }
                }
                else
                {
                    this.visibleItemArray.splice(0, 0, child);
                    visibleFlag = true;
                }
            }
        }
        child = child.previousSibling;
    }
    if (topOffset != 0)
    {
        this._gadget.top += topOffset;
    }
}
component.prototype.onUpBtnTimerFired = function()
{
    this.scrollUp();
    if (this.upBtnTimer)
    {
        this.upBtnTimer.setForOffset(this, "onUpBtnTimerFired", this.timerInterval);
    }
}
component.prototype.onDownBtnTimerFired = function()
{
    this.scrollDown();
    if (this.downBtnTimer)
    {
        this.downBtnTimer.setForOffset(this, "onDownBtnTimerFired", this.timerInterval);
    }
}
component.prototype.onMouseOver = function(isUp)
{
    if (isUp)
    {
        if (this.upBtnTimer)
        {
            this.upBtnTimer.cancel();
            this.upBtnTimer = null;
        }
        try
        {
            this.upBtnTimer = shell.serviceManager.basics.timer;
            if (this.upBtnTimer)
            {
                this.upBtnTimer.setForOffset(this, "onUpBtnTimerFired", this.timerInterval);
            }
        }
        catch (err)
        {
            this.upBtnTimer = null;
        }
    }
    else
    {
        if (this.downBtnTimer)
        {
            this.downBtnTimer.cancel();
            this.downBtnTimer = null;
        }
        try
        {
            this.downBtnTimer = shell.serviceManager.basics.timer;
            if (this.downBtnTimer)
            {
                this.downBtnTimer.setForOffset(this, "onDownBtnTimerFired", this.timerInterval);
            }
        }
        catch (err)
        {
            this.downBtnTimer = null;
        }
    }
}
component.prototype.onMouseOut = function(isUp)
{
    if (isUp && this.upBtnTimer)
    {
        this.upBtnTimer.cancel();
        this.upBtnTimer = null;
    }
    else if (!isUp && this.downBtnTimer)
    {
        this.downBtnTimer.cancel();
        this.downBtnTimer = null;
    }
}
component.prototype.scrollUp = function()
{
    if (this.invisibleItemAboveArray && this.invisibleItemAboveArray.length > 0 &&
        this.visibleItemArray && this.visibleItemArray.length > 0)
    {
        var child = this.invisibleItemAboveArray[this.invisibleItemAboveArray.length-1];
        if (child)
        {
            child.collapsed = false;
        }
        this.invisibleItemAboveArray.splice(this.invisibleItemAboveArray.length-1, 1);
        this.visibleItemArray.splice(0, 0, child);
        child =  this.visibleItemArray[this.visibleItemArray.length-1];
        if (child)
        {
            child.collapsed = true;
        }
        this.visibleItemArray.splice(this.visibleItemArray.length-1, 1);
        this.invisibleItemBelowArray.splice(0, 0, child);
    }
}
component.prototype.scrollDown = function()
{
    if (this.invisibleItemBelowArray && this.invisibleItemBelowArray.length > 0 &&
        this.visibleItemArray && this.visibleItemArray.length > 0)
    {
        var child = this.invisibleItemBelowArray[0];
        if (child)
        {
            child.collapsed = false;
        }
        this.invisibleItemBelowArray.splice(0, 1);
        this.visibleItemArray[this.visibleItemArray.length] = child;
        child =  this.visibleItemArray[0];
        if (child)
        {
            child.collapsed = true;
        }
        this.visibleItemArray.splice(0, 1);
        this.invisibleItemAboveArray[this.invisibleItemAboveArray.length] = child;
    }
}
component.prototype.isSelectable = function(child)
{
    var ret = false;
    if (child && child.hidden == false && child.collapsed == false)
    {
        var attr = child.getAttribute("selectablePopupChild");
        if (attr && attr == "true")
        {
            ret = true;
        }
    }
    return ret;
}
component.prototype.getFirstChild = function()
{
    var walk = this._gadget.firstPopupChild;
    while (walk)
    {
        if (this.isSelectable(walk))
        {
            break;
        }
        walk = walk.nextSibling;
    }
    return walk;
}
component.prototype.getLastChild = function()
{
    var walk = this._gadget.firstPopupChild;
    if (walk && walk.parent)
    {
        walk = walk.parent.lastChild;
    }
    else
    {
        walk = null;
    }
    while (walk)
    {
        if (this.isSelectable(walk))
        {
            break;
        }
        walk = walk.previousSibling;
    }
    return walk;
}
component.prototype.selectFirstChild = function()
{
    var firstChild = this.getFirstChild();
    if (firstChild)
    {
        this._gadget.currentPopupChild = firstChild;
    }
}
component.prototype.selectLastChild = function()
{
    var lastChild = this.getLastChild();
    if (lastChild)
    {
        this._gadget.currentPopupChild = lastChild;
    }
}
component.prototype.selectNextChild = function()
{
    var walk = this._gadget.currentPopupChild;
    if (walk == null || walk == this.getLastChild())
    {
        walk = this.getFirstChild();
    }
    else
    {
        walk = walk.nextSibling;
        while (walk)
        {
            if (this.isSelectable(walk))
            {
                break;
            }
            walk = walk.nextSibling;
        }
    }
    if (walk)
    {
        this._gadget.currentPopupChild = walk;
    }
}
component.prototype.selectPreviousChild = function()
{
    var walk = this._gadget.currentPopupChild;
    if (walk == null || walk == this.getFirstChild())
    {
        walk = this.getLastChild();
    }
    else
    {
        walk = walk.previousSibling;
        while (walk)
        {
            if (this.isSelectable(walk))
            {
                break;
            }
            walk = walk.previousSibling;
        }
    }
    if (walk)
    {
        this._gadget.currentPopupChild = walk;
    }
}
component.prototype.onUp = function()
{
    if (this.overflow && (!this.visibleItemArray || !this.invisibleItemAboveArray || !this.invisibleItemBelowArray)) return;
    var currentEvent = shell.currentEvent;
    var currentChild= this._gadget.currentPopupChild;
    if (this.overflow == false)
    {
        if (currentChild == null)
        {
            this.selectLastChild();
        }
        else
        {
            this.selectPreviousChild();
        }
    }
    else if (this.visibleItemArray.length > 0)
    {
        if (currentChild == null)
        {
            this.scrollToBottom();
            this.selectLastChild();
        }
        else
        {
            if (currentChild != this.visibleItemArray[0])
            {
                this.selectPreviousChild();
            }
            else
            {
                if (this.invisibleItemAboveArray.length > 0)
                {
                    this.scrollUp();
                    this.selectPreviousChild();
                }
                else
                {
                    this.scrollToBottom();
                    this.selectLastChild();
                }
            }
        }
    }
    if (currentEvent)
    {
        currentEvent.stopPropagation();
    }
}
component.prototype.onDown = function()
{
    if (this.overflow && (!this.visibleItemArray || !this.invisibleItemAboveArray || !this.invisibleItemBelowArray)) return;
    var currentEvent = shell.currentEvent;
    var currentChild = this._gadget.currentPopupChild;
    if (this.overflow == false)
    {
        if (currentChild == null)
        {
            this.selectFirstChild();
        }
        else
        {
            this.selectNextChild();
        }
    }
    else if (this.visibleItemArray.length > 0)
    {
        if (currentChild == null)
        {
            this.scrollToTop();
            this.selectFirstChild();
        }
        else
        {
            if (currentChild != this.visibleItemArray[this.visibleItemArray.length-1])
            {
                this.selectNextChild();
            }
            else
            {
                if (this.invisibleItemBelowArray.length > 0)
                {
                    this.scrollDown();
                    this.selectNextChild();
                }
                else
                {
                    this.scrollToTop();
                    this.selectFirstChild();
                }
            }
        }
    }
    if (currentEvent)
    {
        currentEvent.stopPropagation();
    }
}
component.prototype.scrollToTop = function()
{
    var truncatedHeight = this._gadget.contentHeight;
    this.clearArrays();
    if (this.createArrays() == false) return;
    this.scene.layout();
    var totalHeight = this._gadget.contentHeight;
    var child = this._gadget.firstPopupChild;
    if (child && child.parent)
    {
        child = child.parent.lastChild;
    }
    var visibleFlag = false;
    while (child)
    {
        if (this.isSelectable(child))
        {
            if (visibleFlag)
            {
                this.visibleItemArray.splice(0, 0, child);
            }
            else
            {
                var childHeight = child.boxHeight + child.getStyle("marginTop").intValue + child.getStyle("marginBottom").intValue;
                if (totalHeight > truncatedHeight)
                {
                    child.collapsed = true;
                    this.invisibleItemBelowArray.splice(0, 0, child);
                    totalHeight -= childHeight;
                }
                else
                {
                    this.visibleItemArray.splice(0, 0, child);
                    visibleFlag = true;
                }
            }
        }
        child = child.previousSibling;
    }
}
component.prototype.scrollToBottom = function()
{
    var truncatedHeight = this._gadget.contentHeight;
    this.clearArrays();
    if (this.createArrays() == false) return;
    this.scene.layout();
    var totalHeight = this._gadget.contentHeight;
    var child = this._gadget.firstPopupChild;
    var visibleFlag = false;
    while (child)
    {
        if (this.isSelectable(child))
        {
            if (visibleFlag)
            {
                this.visibleItemArray.splice(this.visibleItemArray.length, 0, child);
            }
            else
            {
                var childHeight = child.boxHeight + child.getStyle("marginTop").intValue + child.getStyle("marginBottom").intValue;
                if (totalHeight > truncatedHeight)
                {
                    child.collapsed = true;
                    this.invisibleItemAboveArray.splice(this.invisibleItemAboveArray.length, 0, child);
                    totalHeight -= childHeight;
                }
                else
                {
                    this.visibleItemArray.splice(this.visibleItemArray.length, 0, child);
                    visibleFlag = true;
                }
            }
        }
        child = child.nextSibling;
    }
}
component.prototype.createArrays = function()
{
    var ret = true;
    if (this.visibleItemArray) delete this.visibleItemArray;  
    if (this.invisibleItemBelowArray) delete this.invisibleItemBelowArray;  
    if (this.invisibleItemAboveArray) delete this.invisibleItemAboveArray;  
    this.visibleItemArray = new Array();
    this.invisibleItemBelowArray = new Array();
    this.invisibleItemAboveArray = new Array();
    if (!this.visibleItemArray || !this.invisibleItemBelowArray || !this.invisibleItemAboveArray)
    {
        if (this.visibleItemArray) delete this.visibleItemArray;
        if (this.invisibleItemBelowArray) delete this.invisibleItemBelowArray;
        if (this.invisibleItemAboveArray) delete this.invisibleItemAboveArray;
        ret = false;
    }
    return ret;
}
component.prototype.clearArrays = function()
{
    if (this.visibleItemArray)
    {
        delete this.visibleItemArray;
        this.visibleItemArray = null;
    }
    if (this.invisibleItemAboveArray)
    {
        for (var i = 0; i < this.invisibleItemAboveArray.length; ++i)
        {
            var child = this.invisibleItemAboveArray[i];
            if (child)
            {
                child.collapsed = false;
            }
        }
        delete this.invisibleItemAboveArray;
        this.invisibleItemAboveArray = null;
    }
    if (this.invisibleItemBelowArray)
    {
        for (var i = 0; i < this.invisibleItemBelowArray.length; ++i)
        {
            var child = this.invisibleItemBelowArray[i];
            if (child)
            {
                child.collapsed = false;
            }
        }
        delete this.invisibleItemBelowArray;
        this.invisibleItemBelowArray = null;
    }
}
