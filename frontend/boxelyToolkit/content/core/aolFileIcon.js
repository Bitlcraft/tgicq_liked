/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/core/aolFileIcon.js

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

 File Name:   aolFileIcon.js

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
    this.hasFilePath = false;
    this.hasType     = false;
}
component.prototype.onAttributeSet = function()
{
    var event = shell.currentEvent;
    if (event)
    {
        this.hasFilePath = this.hasFilePath ? this.hasFilePath : (event.attributeName == "filePath");
        this.hasType     = this.hasType ? this.hasType : (event.attributeName == "type");
        if (this.hasFilePath && this.hasType)
        {
            try
            {
                var filePathValue = this._gadget.getAttribute("filePath");
                var sizeValue = this._gadget.getAttribute("type");
                this._gadget.src = shell.getIconForFile(filePathValue, sizeValue);
            }
            catch (e)
            {
                this._gadget.src = null;
            }
        }
    }
}
